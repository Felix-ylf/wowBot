using Prism.Events;

namespace cn.felix.wowBot.Client.Events;

/// <summary>Transient feedback published by application services and shown by the shell.</summary>
public sealed class NotificationEvent : PubSubEvent<string>
{

}
