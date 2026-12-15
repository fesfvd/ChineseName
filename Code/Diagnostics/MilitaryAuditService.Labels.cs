using System.Runtime.CompilerServices;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Chinese_Name.diagnostics;

internal static partial class MilitaryAuditService
{
    internal sealed class LabelObservation
    {
        internal int DrawFrame, MetadataFrame, MeshId;
        internal long Trace = -1;
        internal string Text;
        internal bool Complete, Active, RendererEnabled, Visible;
        internal float X, Y;
    }

    private static ConditionalWeakTable<Army, LabelObservation> Labels = new();

    // Called only after the existing label writer actually ran. Never asks the game to draw.
    internal static LabelObservation LabelDrawn(Army army)
    {
        if (!CanCapture || army?.data == null) return null;
        LabelObservation label = Labels.GetValue(army, _ => new LabelObservation());
        label.DrawFrame = Time.frameCount;
        if (label.Trace == _tracesWritten) return null;
        label.Trace = _tracesWritten;
        label.MetadataFrame = Time.frameCount;
        label.Complete = false;
        return label;
    }

    private static JObject LabelSnapshot(Army army)
    {
        if (!Labels.TryGetValue(army, out LabelObservation label)) return null;
        return new JObject
        {
            ["drawFrame"] = label.DrawFrame, ["metadataFrame"] = label.MetadataFrame,
            ["meshId"] = label.MeshId, ["text"] = label.Text, ["complete"] = label.Complete,
            ["active"] = label.Active, ["rendererEnabled"] = label.RendererEnabled,
            ["visibleToAnyCamera"] = label.Visible, ["x"] = label.X, ["y"] = label.Y,
            ["scope"] = "actual_label_writer_callback_not_pixel_capture"
        };
    }
}
