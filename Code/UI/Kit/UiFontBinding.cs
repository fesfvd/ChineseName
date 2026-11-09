using UnityEngine;
using UnityEngine.UI;
namespace Chinese_Name.ui.kit;
internal enum UiFontRole { Body, Title }
/// <summary>随文本保留语义角色；创建、刷新和原版本地化回调恢复字体，不做每帧扫描。</summary>
internal sealed class UiFontBinding : MonoBehaviour
{
    [SerializeField] internal UiFontRole Role;
    internal void Apply()
    {
        Text text = GetComponent<Text>();
        Font font = UiFont.Get(Role);
        if (text != null && font != null && text.font != font) text.font = font;
    }
}
