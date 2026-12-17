using Avalonia.Controls;
using Avalonia.Input;
using Coworkee.Studio.ViewModels;

namespace Coworkee.Studio.Views;

public sealed partial class AssistantView : UserControl
{
    public AssistantView()
    {
        InitializeComponent();
        // Ctrl+Enter sends; Enter alone is a new line
        PromptBox.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Enter && e.KeyModifiers.HasFlag(KeyModifiers.Control) && DataContext is AssistantViewModel { SendCommand: var send } && send.CanExecute(null))
            {
                send.Execute(null);
                e.Handled = true;
            }
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        // the newest message stays in view while the answer streams
        Conversation.PropertyChanged += (_, e) =>
        {
            if (e.Property == ScrollViewer.ExtentProperty)
            {
                Conversation.ScrollToEnd();
            }
        };
    }
}
