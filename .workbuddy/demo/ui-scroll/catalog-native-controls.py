"""Inspect existing game sprites read-only; export candidate controls for visual review."""
from pathlib import Path
import json
import UnityPy
source=Path('E:/Game/WorldBox.God.Simulator/worldbox_Data/resources.assets')
env=UnityPy.load(str(source))
rows=[]
for obj in env.objects:
    if obj.type.name!='Sprite': continue
    d=obj.read()
    if any(s in d.m_Name.lower() for s in ['button','checkbox','check_box','toggle','slider','dropdown','input','scrollbar']):
        rows.append({'name':d.m_Name,'id':obj.path_id,'w':d.m_Rect.width,'h':d.m_Rect.height,'border':[d.m_Border.x,d.m_Border.y,d.m_Border.z,d.m_Border.w]})
print(json.dumps(rows,ensure_ascii=False))
