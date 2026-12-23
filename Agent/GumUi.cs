using System.Collections.Generic;
using Gum.Forms.Controls;
using Gum.Wireframe;

namespace Boids.Agent
{
    // Reads and clicks the Gum UI for agent mode. Gum's Cursor reads the real mouse itself, so clicks go through
    // Button.PerformClick instead of fake mouse input.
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
