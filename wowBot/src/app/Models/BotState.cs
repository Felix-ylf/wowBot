namespace cn.felix.wowBot.client.Models;

/// <summary>钓鱼状态机的状态。</summary>
public enum BotState
{
    Idle,
    Casting,
    WaitingBite,
    Bite,
    Looting,
    Error
}

public static class BotStateExtensions
{
    public static string ToDisplayText(this BotState state) => state switch
    {
        BotState.Idle => "空闲",
        BotState.Casting => "抛竿中",
        BotState.WaitingBite => "等待咬钩",
        BotState.Bite => "检测到咬钩",
        BotState.Looting => "收杆拾取",
        BotState.Error => "异常",
        _ => state.ToString()
    };
}
