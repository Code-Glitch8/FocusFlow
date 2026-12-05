using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace FocusFlow.Desktop.Views;

public partial class AIVoiceView : UserControl
{
    public AIVoiceView()
    {
        InitializeComponent();
    }

    private void InputTextBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            e.Handled = true;
            if (DataContext is ViewModels.AIAssistantViewModel vm && vm.SendMessageCommand.CanExecute(null))
            {
                vm.SendMessageCommand.Execute(null);
            }
        }
    }
}
