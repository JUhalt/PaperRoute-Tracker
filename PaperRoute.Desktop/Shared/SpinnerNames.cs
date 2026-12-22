using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;

namespace PaperRoute.Desktop.Shared;

// The names of a number box's two buttons. Fluent's ButtonSpinner template
// (Avalonia 12.1.6) gives them an arrow and no name, so a screen reader said
// "button" twice. Up and Down are what Windows Forms' NumericUpDown, today's
// number box, calls its own. Named as each box's template is applied, so
// every number box of the app has them.
public static class SpinnerNames
{
    public const string Up = "Up";
    public const string Down = "Down";

    private static bool s_registered;

    public static void Register()
    {
        if (s_registered)
        {
            return;
        }

        s_registered = true;
        TemplatedControl.TemplateAppliedEvent.AddClassHandler<ButtonSpinner>(OnTemplateApplied, RoutingStrategies.Direct);
    }

    private static void OnTemplateApplied(ButtonSpinner spinner, TemplateAppliedEventArgs e)
    {
        Name(e.NameScope.Find<Button>("PART_IncreaseButton"), Up);
        Name(e.NameScope.Find<Button>("PART_DecreaseButton"), Down);
    }

    private static void Name(Button? button, string name)
    {
        if (button is not null)
        {
            AutomationProperties.SetName(button, name);
        }
    }
}
