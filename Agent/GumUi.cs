using System.Collections.Generic;
using Gum.Forms.Controls;
using Gum.Wireframe;

namespace Boids.Agent
{
    // Reads, clicks and sets the Gum UI for agent mode. Gum's Cursor reads the real mouse itself, so clicks go through
    // Button.PerformClick and slider moves through Slider.Value instead of fake mouse input.
    internal static class GumUi
    {
        internal static UiSnapshot Read(GraphicalUiElement root)
        {
            List<UiButton> buttons = [];
            List<UiSlider> sliders = [];
            Walk(root, button => buttons.Add(new UiButton(button.Text, button.IsEnabled)),
                    (slider, label) => sliders.Add(new UiSlider(label ?? slider.Name, slider.Value, slider.Minimum, slider.Maximum)));
            return new UiSnapshot(buttons, sliders);
        }

        internal static string Click(GraphicalUiElement root, string text)
        {
            Button match = null;
            Walk(root, button => match ??= button.Text == text ? button : null, (_, _) => { });
            if (match == null) return $"no visible button '{text}'; send ui to list them";
            if (!match.IsEnabled) return $"button '{text}' is disabled";
            match.PerformClick();
            return null;
        }

        // Setting Value raises ValueChanged, the same handler a mouse drag runs. Out-of-range values are refused,
        // not clamped, so a caller that asks for 9 on a 0..5 slider learns it instead of silently getting 5.
        internal static string SetSlider(GraphicalUiElement root, string name, double value)
        {
            Slider match = null;
            Walk(root, _ => { }, (slider, label) => match ??= (label ?? slider.Name) == name ? slider : null);
            if (match == null) return $"no visible slider '{name}'; send ui to list them";
            if (!match.IsEnabled) return $"slider '{name}' is disabled";
            if (value < match.Minimum || value > match.Maximum)
                return $"slider '{name}' takes {match.Minimum}..{match.Maximum}, not {value}";
            match.Value = value;
            return null;
        }

        // Visible buttons with text, in layout order. A slider is named by the label just before it
        // ("Cohesion", "Music"); the game's sliders have no names of their own.
        private static void Walk(GraphicalUiElement element, System.Action<Button> onButton, System.Action<Slider, string> onSlider)
        {
            string lastLabel = null;
            foreach (var child in element.Children)
            {
                if (child is not GraphicalUiElement visual || !visual.Visible) continue;
                object control = (visual as InteractiveGue)?.FormsControlAsObject;
                switch (control)
                {
                    // Buttons and sliders hold their own inner controls (a slider's thumb); those are not listed
                    case Button button:
                        if (!string.IsNullOrEmpty(button.Text)) onButton(button);
                        continue;
                    case Slider slider:
                        onSlider(slider, lastLabel);
                        continue;
                    case Label label:
                        lastLabel = label.Text;
                        continue;
                }
                Walk(visual, onButton, onSlider);
            }
        }
    }
}
