namespace FlashConnect.Services.Subscription;

public enum SubscriptionDaysStatus
{
    Unknown,
    Expired,
    Today,
    Remaining,
    ContractMismatch
}

public readonly record struct SubscriptionDaysResult(
    SubscriptionDaysStatus Status,
    int Days);

public enum UnspecifiedDateTimePolicy
{
    /// <summary>未确认契约前拒绝猜测。</summary>
    Reject,
    AssumeUtc,
    AssumeLocal
}

public static class SubscriptionDaysCalculator
{
    /// <summary>
    /// 用后端 Expired 作为过期权威判断；ExpireDate 只用于本地日历天数。
    /// </summary>
    public static SubscriptionDaysResult Calculate(
        DateTime? expireDate,
        bool expired,
        DateTime nowLocal,
        UnspecifiedDateTimePolicy unspecifiedPolicy =
            UnspecifiedDateTimePolicy.Reject,
        TimeZoneInfo? localTimeZone = null)
    {
        if (expired)
            return new SubscriptionDaysResult(SubscriptionDaysStatus.Expired, 0);

        if (!expireDate.HasValue)
            return new SubscriptionDaysResult(SubscriptionDaysStatus.Unknown, 0);

        var timeZone = localTimeZone ?? TimeZoneInfo.Local;
        DateTime expireLocal;

        switch (expireDate.Value.Kind)
        {
            case DateTimeKind.Utc:
                expireLocal = TimeZoneInfo.ConvertTimeFromUtc(
                    expireDate.Value, timeZone);
                break;

            case DateTimeKind.Local:
                // 已经是运行环境本地时间；测试可传 Local 值或使用 UTC/带偏移重载。
                expireLocal = expireDate.Value;
                break;

            default:
                switch (unspecifiedPolicy)
                {
                    case UnspecifiedDateTimePolicy.AssumeUtc:
                        expireLocal = TimeZoneInfo.ConvertTimeFromUtc(
                            DateTime.SpecifyKind(
                                expireDate.Value, DateTimeKind.Utc),
                            timeZone);
                        break;

                    case UnspecifiedDateTimePolicy.AssumeLocal:
                        expireLocal = DateTime.SpecifyKind(
                            expireDate.Value, DateTimeKind.Local);
                        break;

                    default:
                        return new SubscriptionDaysResult(
                            SubscriptionDaysStatus.Unknown, 0);
                }

                break;
        }

        return FromLocalDates(expireLocal.Date, nowLocal.Date);
    }

    /// <summary>
    /// 明确带偏移量的到期时间；按目标本地时区取日历日期。
    /// </summary>
    public static SubscriptionDaysResult CalculateOffset(
        DateTimeOffset? expireDate,
        bool expired,
        DateTime nowLocal,
        TimeZoneInfo? localTimeZone = null)
    {
        if (expired)
            return new SubscriptionDaysResult(SubscriptionDaysStatus.Expired, 0);

        if (!expireDate.HasValue)
            return new SubscriptionDaysResult(SubscriptionDaysStatus.Unknown, 0);

        var timeZone = localTimeZone ?? TimeZoneInfo.Local;
        var expireLocal = TimeZoneInfo.ConvertTime(
            expireDate.Value, timeZone);

        return FromLocalDates(expireLocal.Date, nowLocal.Date);
    }

    private static SubscriptionDaysResult FromLocalDates(
        DateTime expireLocalDate,
        DateTime nowLocalDate)
    {
        var days = (expireLocalDate.Date - nowLocalDate.Date).Days;

        if (days < 0)
        {
            // Expired=false 但日期已过：契约不一致，不在客户端提前判过期。
            return new SubscriptionDaysResult(
                SubscriptionDaysStatus.ContractMismatch, 0);
        }

        return days == 0
            ? new SubscriptionDaysResult(SubscriptionDaysStatus.Today, 0)
            : new SubscriptionDaysResult(SubscriptionDaysStatus.Remaining, days);
    }
}
