using System.Collections.Generic;
using UnityEngine;
using HarmonyLib;

// Adapted from Diplomacy Overhaul by Lapis0x0, through e501cef. See LICENSE.DiplomacyOverhaul.

namespace Chinese_Name.map
{
    // 翻牌的绘制层：正在翻的地块画成一张张牌，盖在国界贴图上面一层。牌是一块地大小（8×8 格），牌面是这块地翻之前、之后的样子，
    // 一格一像素存在一张图集里。按转过的角度带透视，逐列（上下翻是逐行）画成梯形，转到侧面时暗一些。拉得越远一张牌切得越少
    internal sealed class BorderFlipOverlay : System.IDisposable
    {
        const int Zone = BorderGeometry.ZoneSize, AtlasSize = 1024, SlotsPerRow = AtlasSize / Zone, MaxSlots = SlotsPerRow * SlotsPerRow;
        // 透视（视距是牌宽的几倍）、转到侧面时暗多少
        const float Perspective = 2.6f, SideShade = 0.38f;

        private static readonly AccessTools.FieldRef<MapLayer, SpriteRenderer> MapSprite =
            AccessTools.FieldRefAccess<MapLayer, SpriteRenderer>("sprRnd");
        private static readonly System.Func<MapBox, Camera> WorldCamera =
            AccessTools.MethodDelegate<System.Func<MapBox, Camera>>(AccessTools.PropertyGetter(typeof(MapBox), "camera"));
        private readonly ZoneCalculator _calculator;
        private SpriteRenderer Source => MapSprite(_calculator);
        internal BorderFlipOverlay(ZoneCalculator calculator) => _calculator = calculator;

        GameObject _object;
        MeshRenderer _renderer;
        Mesh _mesh;
        Material _material;
        Texture2D _atlas;
        Transform _parent;
        bool _atlasDirty;
        int _next;

        sealed class Entry
        {
            internal int Old, Fresh;
            internal Color32[] OldPixels, NewPixels;
            internal bool Reserved;
        }

        readonly Dictionary<int, Entry> _entries = new Dictionary<int, Entry>();
        readonly Stack<int> _free = new Stack<int>();
        readonly HashSet<int> _touched = new HashSet<int>();
        readonly List<int> _gone = new List<int>();
        readonly List<Vector3> _vertices = new List<Vector3>();
        readonly List<Vector2> _uvs = new List<Vector2>();
        readonly List<Color32> _colors = new List<Color32>();
        readonly List<int> _triangles = new List<int>();
        int _strips = Zone;
        float _ppu = 1f;
        Vector2 _pivot;
        Color _tint = Color.white;

        // 镜头范围（格）：按国界贴图的摆放把镜头两角换成格坐标
        internal Rect CameraView()
        {
            SpriteRenderer source = Source;
            Camera camera = World.world == null ? null : WorldCamera(World.world);
            if (source?.sprite == null || camera == null) return new Rect(0f, 0f, MapBox.width, MapBox.height);
            Sprite sprite = source.sprite;
            float ppu = sprite.pixelsPerUnit;
            Vector3 a = source.transform.InverseTransformPoint(camera.ViewportToWorldPoint(new Vector3(0f, 0f, 0f)));
            Vector3 b = source.transform.InverseTransformPoint(camera.ViewportToWorldPoint(new Vector3(1f, 1f, 0f)));
            return Rect.MinMaxRect(Mathf.Min(a.x, b.x) * ppu + sprite.pivot.x, Mathf.Min(a.y, b.y) * ppu + sprite.pivot.y,
                Mathf.Max(a.x, b.x) * ppu + sprite.pivot.x, Mathf.Max(a.y, b.y) * ppu + sprite.pivot.y);
        }

        // 一帧开始：清空上一帧的牌
        internal void Begin()
        {
            _touched.Clear();
            _vertices.Clear();
            _uvs.Clear();
            _colors.Clear();
            _triangles.Clear();
            SpriteRenderer source = Source;
            Camera camera = World.world == null ? null : WorldCamera(World.world);
            if (source?.sprite != null)
            {
                _ppu = source.sprite.pixelsPerUnit;
                _pivot = source.sprite.pivot;
                _tint = source.color;
            }
            // 一张牌在屏幕上多宽：宽的逐格切成八条，窄的少切几条（看不出透视）
            float pixels = camera == null || camera.orthographicSize <= 0f ? 8f : Screen.height / (2f * camera.orthographicSize) * Zone;
            _strips = pixels >= 24f ? Zone : pixels >= 8f ? 4 : 1;
        }

        // Stage the whole sweep together, including cards that have not started yet.
        internal void Reserve(int zone, Color32[] old, Color32[] fresh)
        {
            Entry entry = Slot(zone);
            if (entry == null) return;
            entry.Reserved = true;
            if (!ReferenceEquals(entry.OldPixels, old)) Write(entry.Old, entry.OldPixels = old);
            if (!ReferenceEquals(entry.NewPixels, fresh)) Write(entry.Fresh, entry.NewPixels = fresh);
        }

        internal void Done(int zone)
        {
            if (_entries.TryGetValue(zone, out Entry entry)) entry.Reserved = false;
        }

        private Entry Slot(int zone)
        {
            if (_entries.TryGetValue(zone, out Entry entry)) return entry;
            if (_free.Count + MaxSlots - _next < 2) return null;
            entry = new Entry { Old = Take(), Fresh = Take() };
            _entries.Add(zone, entry);
            return entry;
        }

        // 一张正在翻的牌：pProgress 0~1（过了一半是新样子）；pVertical 绕横轴上下翻；pLift 哪一边先翘起来（+1 坐标大的那边）
        // 牌面按地块里的行优先排（第 ly 行第 lx 格在 ly * 8 + lx）
        internal void Card(int pZone, int pX0, int pY0, Color32[] pOld, Color32[] pNew, float pProgress, bool pVertical, float pLift)
        {
            Entry entry = Slot(pZone);
            if (entry == null) return;
            entry.Reserved = false;
            if (!ReferenceEquals(entry.OldPixels, pOld)) Write(entry.Old, entry.OldPixels = pOld);
            if (!ReferenceEquals(entry.NewPixels, pNew)) Write(entry.Fresh, entry.NewPixels = pNew);
            _touched.Add(pZone);

            float theta = Mathf.PI * Mathf.Clamp01(pProgress);
            bool front = theta < Mathf.PI / 2f;
            float phi = front ? theta : Mathf.PI - theta, c = Mathf.Cos(phi), s = (front ? 1f : -1f) * pLift * Mathf.Sin(phi);
            float focal = Zone * Perspective, cx = pX0 + Zone / 2f, cy = pY0 + Zone / 2f;
            int slot = front ? entry.Old : entry.Fresh, sx = slot % SlotsPerRow * Zone, sy = slot / SlotsPerRow * Zone;
            float light = 1f - SideShade * Mathf.Sin(theta);
            var color = new Color32((byte)(255f * light * _tint.r), (byte)(255f * light * _tint.g), (byte)(255f * light * _tint.b),
                (byte)(255f * _tint.a));
            float width = Zone / (float)_strips;
            for (int j = 0; j < _strips; j++)
            {
                float u0 = -Zone / 2f + j * width, u1 = u0 + width;
                float k0 = focal / (focal - u0 * s), k1 = focal / (focal - u1 * s);
                float at0 = u0 * c * k0, at1 = u1 * c * k1, half0 = Zone * k0 / 2f, half1 = Zone * k1 / 2f;
                int index = _vertices.Count;
                if (pVertical)
                {
                    _vertices.Add(Local(cx - half0, cy + at0));
                    _vertices.Add(Local(cx + half0, cy + at0));
                    _vertices.Add(Local(cx + half1, cy + at1));
                    _vertices.Add(Local(cx - half1, cy + at1));
                    float v0 = (sy + j * width + 0.02f) / AtlasSize, v1 = (sy + (j + 1) * width - 0.02f) / AtlasSize;
                    float uL = (sx + 0.02f) / AtlasSize, uR = (sx + Zone - 0.02f) / AtlasSize;
                    _uvs.Add(new Vector2(uL, v0));
                    _uvs.Add(new Vector2(uR, v0));
                    _uvs.Add(new Vector2(uR, v1));
                    _uvs.Add(new Vector2(uL, v1));
                }
                else
                {
                    _vertices.Add(Local(cx + at0, cy - half0));
                    _vertices.Add(Local(cx + at1, cy - half1));
                    _vertices.Add(Local(cx + at1, cy + half1));
                    _vertices.Add(Local(cx + at0, cy + half0));
                    float ut0 = (sx + j * width + 0.02f) / AtlasSize, ut1 = (sx + (j + 1) * width - 0.02f) / AtlasSize;
                    float vB = (sy + 0.02f) / AtlasSize, vT = (sy + Zone - 0.02f) / AtlasSize;
                    _uvs.Add(new Vector2(ut0, vB));
                    _uvs.Add(new Vector2(ut1, vB));
                    _uvs.Add(new Vector2(ut1, vT));
                    _uvs.Add(new Vector2(ut0, vT));
                }
                for (int n = 0; n < 4; n++) _colors.Add(color);
                _triangles.Add(index);
                _triangles.Add(index + 1);
                _triangles.Add(index + 2);
                _triangles.Add(index);
                _triangles.Add(index + 2);
                _triangles.Add(index + 3);
            }
        }

        // 一帧画完：已结束且本帧未画的牌收回图集位置；未开翻的预留牌继续保留。
        internal void End()
        {
            if (_entries.Count > _touched.Count)
            {
                _gone.Clear();
                foreach (KeyValuePair<int, Entry> pair in _entries)
                    if (!pair.Value.Reserved && !_touched.Contains(pair.Key)) _gone.Add(pair.Key);
                foreach (int id in _gone)
                {
                    _free.Push(_entries[id].Old);
                    _free.Push(_entries[id].Fresh);
                    _entries.Remove(id);
                }
            }
            SpriteRenderer source = Source;
            if (_vertices.Count == 0 || source?.sprite == null || !source.enabled)
            {
                Hide(false);
                return;
            }
            Ensure(source);
            if (_atlasDirty)
            {
                _atlas.Apply(false);
                _atlasDirty = false;
            }
            _mesh.Clear();
            _mesh.SetVertices(_vertices);
            _mesh.SetUVs(0, _uvs);
            _mesh.SetColors(_colors);
            _mesh.SetTriangles(_triangles, 0);
            _renderer.sortingLayerID = source.sortingLayerID;
            _renderer.sortingOrder = source.sortingOrder + 2;
            if (!_renderer.enabled) _renderer.enabled = true;
        }

        // 没有在翻的牌：不画；pRelease 时连图集位置也全收回（换世界、换图层、交还原版）
        internal void Hide(bool pRelease = true)
        {
            if (_renderer != null && _renderer.enabled) _renderer.enabled = false;
            if (!pRelease) return;
            _entries.Clear();
            _free.Clear();
            _next = 0;
        }

        int Take()
        {
            if (_free.Count > 0) return _free.Pop();
            return _next < MaxSlots ? _next++ : 0;
        }

        void Write(int pSlot, Color32[] pPixels)
        {
            if (_atlas == null) CreateAtlas();
            _atlas.SetPixels32(pSlot % SlotsPerRow * Zone, pSlot / SlotsPerRow * Zone, Zone, Zone, pPixels);
            _atlasDirty = true;
        }

        void CreateAtlas()
        {
            _atlas = new Texture2D(AtlasSize, AtlasSize, TextureFormat.RGBA32, false)
            {
                name = "cn_smooth_border_flip", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp
            };
        }

        // 格坐标换成国界贴图下的本地坐标
        Vector3 Local(float pX, float pY) => new Vector3((pX - _pivot.x) / _ppu, (pY - _pivot.y) / _ppu, 0f);

        // 挂在国界贴图下面，用同一种材质（精灵着色器，乘顶点色），换上图集。热重载后旧的节点拆掉重建
        void Ensure(SpriteRenderer pSource)
        {
            if (_atlas == null) CreateAtlas();
            if (_object != null && _parent == pSource.transform) return;
            ReleaseGeometry();
            Transform old = pSource.transform.Find("cn_smooth_border_flip");
            if (old != null) Object.Destroy(old.gameObject);
            _object = new GameObject("cn_smooth_border_flip") { layer = pSource.gameObject.layer };
            _parent = pSource.transform;
            _object.transform.SetParent(_parent, false);
            _object.transform.localPosition = Vector3.zero;
            _object.transform.localRotation = Quaternion.identity;
            _object.transform.localScale = Vector3.one;
            _mesh = new Mesh { name = "cn_smooth_border_flip", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            _mesh.MarkDynamic();
            _object.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _renderer = _object.AddComponent<MeshRenderer>();
            _material = new Material(pSource.sharedMaterial) { mainTexture = _atlas };
            _renderer.sharedMaterial = _material;
            _renderer.enabled = false;
        }

        private void ReleaseGeometry()
        {
            if (_object != null) Object.Destroy(_object);
            if (_mesh != null) Object.Destroy(_mesh);
            if (_material != null) Object.Destroy(_material);
            _object = null;
            _mesh = null;
            _material = null;
            _renderer = null;
            _parent = null;
        }

        public void Dispose()
        {
            Hide();
            ReleaseGeometry();
            if (_atlas != null) Object.Destroy(_atlas);
            _atlas = null;
            _atlasDirty = false;
        }
    }
}
