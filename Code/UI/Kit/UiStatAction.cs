using System;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui.kit;

/// <summary>Lets an explicit action on a pooled statistics row open on the first tap.</summary>
internal sealed class UiStatAction : MonoBehaviour
{
    private Action _action;

    internal static void Bind(KeyValueField row, Action action)
    {
        var binding = row.GetComponent<UiStatAction>();
        if (binding == null)
        {
            binding = row.gameObject.AddComponent<UiStatAction>();
            // The native value callback waits for a tooltip on touch input.
            row.value.GetComponent<Button>().onClick.AddListener(binding.Click);
        }
        binding._action = action;
    }

    private void Click() => _action?.Invoke();

    private void OnDisable() => _action = null;
}
