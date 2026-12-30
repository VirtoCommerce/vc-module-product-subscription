using System;
using VirtoCommerce.CoreModule.Core.Currency;

namespace VirtoCommerce.ProductSubscription.Core.Models;

public static class SubscriptionSchedule
{
    private const int DaysPerWeek = 7;
    private const int MaxDayOfMonth = 31;
    // Stops a runaway loop on bad data; a real schedule never skips this many intervals.
    private const int MaxSkippedIntervals = 1000;
    // Noon UTC: a common renewal date reads as the same calendar day for customers from UTC-11 to UTC+11.
    private const int CommonDateHour = 12;
    private const decimal FullPercent = 100m;
    private const int MoneyDecimals = 2;

    public static DateTime AddInterval(DateTime date, SubscriptionIntervalUnit unit, int count)
    {
        var safeCount = Math.Max(1, count);

        return unit switch
        {
            SubscriptionIntervalUnit.Day => date.AddDays(safeCount),
            SubscriptionIntervalUnit.Week => date.AddDays(DaysPerWeek * safeCount),
            SubscriptionIntervalUnit.Month => date.AddMonths(safeCount),
            SubscriptionIntervalUnit.Year => date.AddYears(safeCount),
            _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, null),
        };
    }

    /// <summary>
    /// Like <see cref="AddInterval(DateTime, SubscriptionIntervalUnit, int)"/>, but monthly and yearly steps land on
    /// <paramref name="anchorDay"/> (clamped to the month's length), so Jan 31 → Feb 28 → Mar 31 instead of staying on the 28th.
    /// </summary>
    public static DateTime AddInterval(DateTime date, SubscriptionIntervalUnit unit, int count, int? anchorDay)
    {
        var next = AddInterval(date, unit, count);
        if (anchorDay is not (>= 1 and <= MaxDayOfMonth) || unit is not (SubscriptionIntervalUnit.Month or SubscriptionIntervalUnit.Year))
        {
            return next;
        }

        var day = Math.Min(anchorDay.Value, DateTime.DaysInMonth(next.Year, next.Month));
        return new DateTime(next.Year, next.Month, day, next.Hour, next.Minute, next.Second, next.Kind).AddTicks(next.Ticks % TimeSpan.TicksPerSecond);
    }

    /// <summary>
    /// Advances the next order date from its previous value (never from "now"), skipping whole intervals
    /// until it lands in the future, so a late scheduler run never shifts the schedule.
    /// </summary>
    public static DateTime NextAfter(DateTime previous, SubscriptionIntervalUnit unit, int count, DateTime utcNow)
    {
        return NextAfter(previous, unit, count, utcNow, anchorDay: null);
    }

    /// <inheritdoc cref="NextAfter(DateTime, SubscriptionIntervalUnit, int, DateTime)"/>
    public static DateTime NextAfter(DateTime previous, SubscriptionIntervalUnit unit, int count, DateTime utcNow, int? anchorDay)
    {
        var next = AddInterval(previous, unit, count, anchorDay);
        var guard = 0;
        while (next <= utcNow && guard++ < MaxSkippedIntervals)
        {
            next = AddInterval(next, unit, count, anchorDay);
        }

        return next;
    }

    /// <summary>The order date that follows <paramref name="from"/> on the subscription's own schedule.</summary>
    public static DateTime Next(Subscription subscription, DateTime from)
    {
        ArgumentNullException.ThrowIfNull(subscription);

        return Next(subscription, from, subscription.IntervalUnit, subscription.IntervalCount);
    }

    /// <summary>
    /// The order date that follows <paramref name="from"/> with the given frequency: the plan's common renewal date for a
    /// yearly subscription that has one, otherwise one interval later.
    /// </summary>
    public static DateTime Next(Subscription subscription, DateTime from, SubscriptionIntervalUnit unit, int count)
    {
        ArgumentNullException.ThrowIfNull(subscription);

        return unit == SubscriptionIntervalUnit.Year && subscription is { RenewalMonth: not null, RenewalDay: not null }
            ? NextCommonDate(from, subscription.RenewalMonth.Value, subscription.RenewalDay.Value, subscription.MinTermDays, count)
            : AddInterval(from, unit, count, subscription.EffectiveAnchorDay);
    }

    /// <summary>
    /// Advances the subscription from its previous order date (never from "now") until the next one is in the future, so a
    /// late scheduler run never shifts the schedule.
    /// </summary>
    public static DateTime NextAfter(Subscription subscription, DateTime utcNow)
    {
        ArgumentNullException.ThrowIfNull(subscription);

        var next = Next(subscription, subscription.NextOrderDate);
        var guard = 0;
        while (next <= utcNow && guard++ < MaxSkippedIntervals)
        {
            next = Next(subscription, next);
        }

        return next;
    }

    /// <summary>
    /// The first <paramref name="month"/>/<paramref name="day"/> after <paramref name="from"/> that is at least
    /// <paramref name="minTermDays"/> away, plus the further years of a frequency longer than one. 29 February falls on
    /// the 28th in a common year.
    /// </summary>
    public static DateTime NextCommonDate(DateTime from, int month, int day, int minTermDays, int years = 1)
    {
        var earliest = from.Date.AddDays(Math.Max(1, minTermDays));
        var year = earliest.Year;
        if (CommonDate(year, month, day) < earliest)
        {
            year++;
        }

        return CommonDate(year + Math.Max(1, years) - 1, month, day);
    }

    private static DateTime CommonDate(int year, int month, int day)
    {
        return new DateTime(year, month, Math.Min(day, DateTime.DaysInMonth(year, month)), CommonDateHour, 0, 0, DateTimeKind.Utc);
    }

    /// <summary>
    /// The earliest next delivery the module sets on its own (on a resume, a frequency change or an import): far enough
    /// ahead for the reminder to go out its lead days before the order.
    /// </summary>
    public static DateTime EarliestNextOrderDate(DateTime utcNow, int reminderLeadDays)
    {
        return utcNow.AddDays(1 + Math.Max(0, reminderLeadDays));
    }

    public static decimal ApplyDiscount(decimal price, SubscriptionDiscountType discountType, decimal discountValue)
    {
        var discount = GetDiscountPerItem(price, discountType, discountValue);
        return Math.Max(0, price - discount);
    }

    public static decimal GetDiscountPerItem(decimal price, SubscriptionDiscountType discountType, decimal discountValue)
    {
        return discountType switch
        {
            SubscriptionDiscountType.Percent => Math.Round(price * Math.Clamp(discountValue, 0, FullPercent) / FullPercent, MoneyDecimals, MidpointRounding.AwayFromZero),
            SubscriptionDiscountType.FixedAmount => Math.Min(price, Math.Max(0, discountValue)),
            _ => 0m,
        };
    }

    public static string Describe(SubscriptionIntervalUnit unit, int count)
    {
        var name = unit.ToString().ToLowerInvariant();
        return count == 1 ? $"every {name}" : $"every {count} {name}s";
    }

    public static decimal Round(decimal amount, Currency currency)
    {
        return currency?.RoundingPolicy?.RoundMoney(amount, currency) ?? Math.Round(amount, MoneyDecimals, MidpointRounding.AwayFromZero);
    }
}
