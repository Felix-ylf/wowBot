using Prism.Commands;
using Prism.Mvvm;
using Prism.Events;
using cn.felix.wowBot.client.Events;
using cn.felix.wowBot.client.Services;

namespace cn.felix.wowBot.client.ViewModels;

public sealed class RunViewModel : BindableBase
{
    public RunViewModel(BotSession session, IEventAggregator events)
    {
        Session = session;
        StartCommand = new DelegateCommand(session.StartBot, () => !Session.IsRunning)
            .ObservesProperty(() => Session.IsRunning);
        StopCommand = new DelegateCommand(session.StopBot, () => Session.IsRunning)
            .ObservesProperty(() => Session.IsRunning);
        InitializeParametersCommand = new DelegateCommand(session.InitializeParameters, () => !Session.IsRunning).ObservesProperty(() => Session.IsRunning);
        InitializeSampleCommand = new DelegateCommand(session.InitializeSample, () => !Session.IsRunning)
            .ObservesProperty(() => Session.IsRunning);
        CalibrateCommand = new DelegateCommand(() => events.GetEvent<NavigateEvent>().Publish(1));
    }

    public BotSession Session { get; }
    public DelegateCommand StartCommand { get; }
    public DelegateCommand StopCommand { get; }
    public DelegateCommand InitializeParametersCommand { get; }
    public DelegateCommand InitializeSampleCommand { get; }
    public DelegateCommand CalibrateCommand { get; }
}
