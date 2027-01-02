using System.ComponentModel.DataAnnotations;
using SISB.Framework.Time;

namespace SISB.Web.UI.Validation;

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter)]
public sealed class DateOnlyNotDefaultAttribute : ValidationAttribute
{
    public override bool IsValid(object? value) =>
        value is null || value is DateOnly date && date != DateOnly.MinValue;
}

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter)]
public sealed class NotAfterBangladeshTodayAttribute : ValidationAttribute
{
    public override bool IsValid(object? value) =>
        value is null || value is DateOnly date &&
        date <= DateOnly.FromDateTime(BangladeshTime.Today);
}

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter)]
public sealed class NotBeforeBangladeshTodayAttribute : ValidationAttribute
{
    public override bool IsValid(object? value) =>
        value is null || value is DateOnly date &&
        date >= DateOnly.FromDateTime(BangladeshTime.Today);
}
