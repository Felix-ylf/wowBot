using System.Collections.Specialized;
using System.Windows.Controls;
using System.Windows.Input;
using cn.felix.wowBot.Model.Assistant;
using cn.felix.wowBot.Client.ViewModels;
namespace cn.felix.wowBot.Client.Views;
public partial class AssistantView : UserControl
{
    private bool followLatest = true;
    private INotifyCollectionChanged? observedMessages;

    public AssistantView()
    {
        InitializeComponent();
        Loaded += (_, _) => ObserveMessages();
        DataContextChanged += (_, _) => { if (IsLoaded) ObserveMessages(); };
        Unloaded += (_, _) =>
        {
            if (observedMessages is not null) observedMessages.CollectionChanged -= MessagesChanged;
            observedMessages = null;
            (DataContext as AssistantViewModel)?.StopVoice();
        };
    }

    private void ObserveMessages()
    {
        if (observedMessages is not null) observedMessages.CollectionChanged -= MessagesChanged;
        observedMessages = (DataContext as AssistantViewModel)?.Messages;
        if (observedMessages is not null) observedMessages.CollectionChanged += MessagesChanged;
        followLatest = true;
        ConversationScroll.ScrollToEnd();
    }

    private void MessagesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        // Sending a question (keyboard, button or voice) starts following the new reply.
        // Streaming replacements must not override a user's decision to read history.
        if (e.Action == NotifyCollectionChangedAction.Reset ||
            (e.Action == NotifyCollectionChangedAction.Add &&
             e.NewItems?.OfType<AssistantMessage>().Any(m => m.Role == "user") == true))
        {
            followLatest = true;
            ConversationScroll.ScrollToEnd();
        }
    }

    private void ConversationScroll_ScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (!ReferenceEquals(e.OriginalSource, ConversationScroll)) return;
        if (e.ExtentHeightChange != 0 || e.ViewportHeightChange != 0)
        {
            // Layout has now measured the streamed text. Preserve the previous follow state.
            if (followLatest) ConversationScroll.ScrollToEnd();
        }
        else if (e.VerticalChange != 0)
        {
            // Scrolling away pauses following; returning to the bottom resumes it.
            followLatest = ConversationScroll.ScrollableHeight - ConversationScroll.VerticalOffset <= 2;
        }
    }

    private void Voice_Down(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is AssistantViewModel vm && vm.ListenCommand.CanExecute())
        {
            vm.ListenCommand.Execute();
            ((Button)sender).CaptureMouse();
        }
        e.Handled = true;
    }
    private void Voice_Up(object sender, MouseButtonEventArgs e)
    {
        (DataContext as AssistantViewModel)?.FinishListening();
        releasingVoice = true;
        ((Button)sender).ReleaseMouseCapture();
        releasingVoice = false;
        e.Handled = true;
    }
    private bool releasingVoice;
    private void Voice_LostCapture(object sender, MouseEventArgs e)
    {
        if (!releasingVoice) (DataContext as AssistantViewModel)?.StopVoice();
    }

    private void Input_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        // Leave IME confirmation keys to the input method and Shift+Enter to the TextBox.
        if (e.Key != Key.Return || Keyboard.Modifiers != ModifierKeys.None) return;

        e.Handled = true;
        if (DataContext is AssistantViewModel viewModel && viewModel.SendCommand.CanExecute())
            viewModel.SendCommand.Execute();
    }
}
