using Prism.Commands;
using Prism.Mvvm;
using Prism.Events;
using cn.felix.wowBot.Client.Events;
using cn.felix.wowBot.Client.Services;

namespace cn.felix.wowBot.Client.ViewModels;

public sealed class AudioViewModel : BindableBase
{
    public AudioViewModel(BotSession session, IEventAggregator events)
    {
        Session = session;
        StartListeningCommand = new DelegateCommand(session.StartAudio, () => !Session.IsAudioRunning)
            .ObservesProperty(() => Session.IsAudioRunning);
        StopListeningCommand = new DelegateCommand(session.StopAudio, () => Session.IsAudioRunning && !Session.IsRunning)
            .ObservesProperty(() => Session.IsAudioRunning).ObservesProperty(() => Session.IsRunning);
        RecordSampleCommand = new DelegateCommand(session.RecordSample, () => Session.IsAudioRunning && !Session.IsRunning)
            .ObservesProperty(() => Session.IsAudioRunning).ObservesProperty(() => Session.IsRunning);
        BackCommand = new DelegateCommand(() => events.GetEvent<NavigateEvent>().Publish(0));
    }

    public BotSession Session { get; }
    public DelegateCommand StartListeningCommand { get; }
    public DelegateCommand StopListeningCommand { get; }
    public DelegateCommand RecordSampleCommand { get; }
    public DelegateCommand BackCommand { get; }
}
