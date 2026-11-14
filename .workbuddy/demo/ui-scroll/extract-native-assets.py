"""Read original game assets for the local HTML review; never modify game data."""
from pathlib import Path
import json
import UnityPy
source = Path('E:/Game/WorldBox.God.Simulator/worldbox_Data/resources.assets')
env = UnityPy.load(str(source))
paths = {}
wanted = {'windowBig', 'windowBigNoTitle', 'special_buttonGray', 'button', 'tab_button', 'tab_button_sort_selected', 'tab_button_selected', 'buttonMedium', 'buttonLong', 'button2', 'darkInputFieldEmpty', 'InputFieldBackground', 'DropdownArrow', 'ScrollBar_Handle', 'buttonBorder', 'buttonSelected'}
# The asset bundle contains duplicate names. Pin the bordered original button.
pinned = {'button': 22484}
output = Path(__file__).parent / 'native-assets'
output.mkdir(exist_ok=True)
for obj in env.objects:
    if obj.type.name == 'Sprite':
        data = obj.read()
        name = data.m_Name
        if name in wanted and (name not in pinned or obj.path_id == pinned[name]):
            paths[name] = {'id': obj.path_id, 'rect': {'x':data.m_Rect.x,'y':data.m_Rect.y,'width':data.m_Rect.width,'height':data.m_Rect.height}, 'border': {'x':data.m_Border.x,'y':data.m_Border.y,'z':data.m_Border.z,'w':data.m_Border.w}}
            data.image.save(output / (name + '.png'))
# Multiplicative tint is equivalent to Unity Image.color; pixel geometry is unchanged.
derivatives = {}
for original in ['buttonLong', 'buttonMedium', 'button']:
    from PIL import Image
    img = Image.open(output / (original + '.png')).convert('RGBA')
    img.putdata([(r, round(g * .86), round(b * .68), a) for r,g,b,a in img.get_flattened_data()])
    target = original + 'Warm.png'
    img.save(output / target)
    derivatives[target] = {'source': original + '.png', 'multiplyRGBA': [1, .86, .68, 1]}
manifest = {'source': str(source), 'sprites': paths, 'derivatives': derivatives}
(output / 'provenance.json').write_text(json.dumps(manifest, ensure_ascii=False, indent=2), encoding='utf-8')
print(json.dumps(manifest, ensure_ascii=False, indent=2))
