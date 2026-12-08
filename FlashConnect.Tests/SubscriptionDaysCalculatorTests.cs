using System.Text.Json;
using FlashConnect.Models;
using FlashConnect.Services.Subscription;

namespace FlashConnect.Tests;

public class SubscriptionDaysCalculatorTests
{
    private static readonly DateTime Today =
        new(2026, 11, 22, 10, 0, 0, DateTimeKind.Local);

    private static readonly TimeZoneInfo Utc8 =
        TimeZoneInfo.CreateCustomTimeZone(
            "Test/UTC+08", TimeSpan.FromHours(8),
            "UTC+08", "UTC+08");

    private static DateTime Local(
        int year, int month, int day, int hour = 10)
        => DateTime.SpecifyKind(
            new DateTime(year, month, day, hour, 0, 0),
            DateTimeKind.Local);

    [Fact]
    public void Expired_Flag_Wins()
    {
        var result = SubscriptionDaysCalculator.Calculate(
            Today.AddDays(-1), expired: true, Today);

        Assert.Equal(SubscriptionDaysStatus.Expired, result.Status);
        Assert.Equal(0, result.Days);
    }

    [Fact]
    public void Null_ExpireDate_Is_Unknown()
    {
        var result = SubscriptionDaysCalculator.Calculate(
            null, expired: false, Today);

        Assert.Equal(SubscriptionDaysStatus.Unknown, result.Status);
    }

    [Fact]
    public void Same_Calendar_Day_Is_Today_Even_If_Later()
    {
        var expire = Today.Date.AddHours(23).AddMinutes(59);
        expire = DateTime.SpecifyKind(expire, DateTimeKind.Local);

        var result = SubscriptionDaysCalculator.Calculate(
            expire, expired: false, Today);

        Assert.Equal(SubscriptionDaysStatus.Today, result.Status);
        Assert.Equal(0, result.Days);
    }

    [Fact]
    public void Tomorrow_Is_One_Day()
    {
        var expire = DateTime.SpecifyKind(
            Today.Date.AddDays(1).AddHours(9), DateTimeKind.Local);

        var result = SubscriptionDaysCalculator.Calculate(
            expire, expired: false, Today);

        Assert.Equal(SubscriptionDaysStatus.Remaining, result.Status);
        Assert.Equal(1, result.Days);
    }

    [Fact]
    public void Past_Date_With_Expired_False_Is_ContractMismatch()
    {
        var expire = DateTime.SpecifyKind(
            Today.Date.AddDays(-1), DateTimeKind.Local);

        var result = SubscriptionDaysCalculator.Calculate(
            expire, expired: false, Today);

        Assert.Equal(SubscriptionDaysStatus.ContractMismatch, result.Status);
        Assert.Equal(0, result.Days);
    }

    [Fact]
    public void Unspecified_Is_Rejected_Until_Contract_Confirmed()
    {
        var expire = new DateTime(2026, 11, 29, 22, 0, 0,
            DateTimeKind.Unspecified);

        var result = SubscriptionDaysCalculator.Calculate(
            expire, expired: false, Today,
            UnspecifiedDateTimePolicy.Reject);

        Assert.Equal(SubscriptionDaysStatus.Unknown, result.Status);
    }

    [Fact]
    public void Utc_Is_Converted_To_Local_Calendar_Day()
    {
        var expireUtc = new DateTime(2026, 11, 29, 12, 0, 0,
            DateTimeKind.Utc);
        var expireLocal = expireUtc.ToLocalTime();
        var now = DateTime.SpecifyKind(
            expireLocal.Date.AddDays(-1), DateTimeKind.Local);

        var result = SubscriptionDaysCalculator.Calculate(
            expireUtc, expired: false, now);

        Assert.Equal(SubscriptionDaysStatus.Remaining, result.Status);
        Assert.Equal(1, result.Days);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(6)]
    [InlineData(7)]
    public void Calendar_Day_Differences_Are_Exact(int days)
    {
        var expire = DateTime.SpecifyKind(
            Today.Date.AddDays(days).AddHours(9),
            DateTimeKind.Local);

        var result = SubscriptionDaysCalculator.Calculate(
            expire, expired: false, Today);

        Assert.Equal(SubscriptionDaysStatus.Remaining, result.Status);
        Assert.Equal(days, result.Days);
    }

    [Fact]
    public void Tomorrow_Early_Morning_Is_One_Day_Near_Midnight()
    {
        var now = DateTime.SpecifyKind(
            Today.Date.AddHours(23).AddMinutes(59),
            DateTimeKind.Local);
        var expire = DateTime.SpecifyKind(
            Today.Date.AddDays(1).AddMinutes(1),
            DateTimeKind.Local);

        var result = SubscriptionDaysCalculator.Calculate(
            expire, expired: false, now);

        Assert.Equal(SubscriptionDaysStatus.Remaining, result.Status);
        Assert.Equal(1, result.Days);
    }

    [Fact]
    public void Tomorrow_Late_Evening_Is_Still_One_Day()
    {
        var now = DateTime.SpecifyKind(
            Today.Date.AddMinutes(1), DateTimeKind.Local);
        var expire = DateTime.SpecifyKind(
            Today.Date.AddDays(1).AddHours(23).AddMinutes(59),
            DateTimeKind.Local);

        var result = SubscriptionDaysCalculator.Calculate(
            expire, expired: false, now);

        Assert.Equal(SubscriptionDaysStatus.Remaining, result.Status);
        Assert.Equal(1, result.Days);
    }

    [Fact]
    public void Today_Is_Zero_And_Not_Expired()
    {
        var expire = DateTime.SpecifyKind(
            Today.Date.AddHours(23).AddMinutes(59),
            DateTimeKind.Local);

        var result = SubscriptionDaysCalculator.Calculate(
            expire, expired: false, Today);

        Assert.Equal(SubscriptionDaysStatus.Today, result.Status);
        Assert.Equal(0, result.Days);
    }

    [Fact]
    public void Utc_Conversion_Uses_Injected_TimeZone()
    {
        var expireUtc = new DateTime(2026, 11, 29, 20, 0, 0,
            DateTimeKind.Utc);
        // UTC+08：2026-11-30 04:00；从 11-29 10:00 看是 1 个日历日。
        var now = Local(2026, 11, 29, 10);

        var result = SubscriptionDaysCalculator.Calculate(
            expireUtc, expired: false, now,
            localTimeZone: Utc8);

        Assert.Equal(SubscriptionDaysStatus.Remaining, result.Status);
        Assert.Equal(1, result.Days);
    }

    [Fact]
    public void Unspecified_AssumeUtc_Uses_Injected_TimeZone()
    {
        var expire = new DateTime(2026, 11, 29, 20, 0, 0,
            DateTimeKind.Unspecified);
        var now = Local(2026, 11, 29, 10);

        var result = SubscriptionDaysCalculator.Calculate(
            expire, expired: false, now,
            UnspecifiedDateTimePolicy.AssumeUtc,
            Utc8);

        Assert.Equal(SubscriptionDaysStatus.Remaining, result.Status);
        Assert.Equal(1, result.Days);
    }

    [Fact]
    public void Offset_ExpireDate_Uses_Target_Calendar_Day()
    {
        var expire = new DateTimeOffset(
            2026, 11, 29, 0, 0, 0, TimeSpan.FromHours(8));
        var now = Local(2026, 11, 25, 10);

        var result = SubscriptionDaysCalculator.CalculateOffset(
            expire, expired: false, now, Utc8);

        Assert.Equal(SubscriptionDaysStatus.Remaining, result.Status);
        Assert.Equal(4, result.Days);
    }

    [Fact]
    public void Production_Json_Is_Unspecified_And_Uses_Client_Calendar_Days()
    {
        const string json =
            "{\"hasSubscription\":true," +
            "\"expireDate\":\"2026-11-29T14:57:59.0347622\"," +
            "\"expired\":false,\"daysRemaining\":5}";

        var dto = JsonSerializer.Deserialize<SubscriptionResponse>(json);

        Assert.NotNull(dto);
        Assert.Equal(
            DateTimeKind.Unspecified, dto!.ExpireDate!.Value.Kind);

        // UTC 14:57 -> UTC+08 22:57；本地日期仍是 11-29。
        // 本地当前 11-23 23:00，日历差为 6；服务端 floor 会得到 5。
        var result = SubscriptionDaysCalculator.Calculate(
            dto.ExpireDate,
            dto.Expired,
            Local(2026, 11, 23, 23),
            UnspecifiedDateTimePolicy.AssumeUtc,
            Utc8);

        Assert.Equal(SubscriptionDaysStatus.Remaining, result.Status);
        Assert.Equal(6, result.Days);
        Assert.NotEqual(dto.DaysRemaining, result.Days);
    }
}
