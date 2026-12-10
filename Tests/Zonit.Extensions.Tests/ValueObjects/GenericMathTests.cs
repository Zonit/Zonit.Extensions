using System.Numerics;

namespace Zonit.Extensions.Tests.ValueObjects;

/// <summary>
/// The operator interfaces route generic code to the types' own operators.
/// </summary>
public class GenericMathTests
{
    private static T Sum<T>(T zero, params T[] values) where T : IAdditionOperators<T, T, T>
    {
        var total = zero;
        foreach (var value in values)
            total += value;
        return total;
    }

    private static T Difference<T>(T left, T right) where T : ISubtractionOperators<T, T, T> => left - right;

    private static T Negate<T>(T value) where T : IUnaryNegationOperators<T, T> => -value;

    private static TResult Scale<T, TOther, TResult>(T value, TOther factor) where T : IMultiplyOperators<T, TOther, TResult> => value * factor;

    private static TResult Divide<T, TOther, TResult>(T value, TOther divisor) where T : IDivisionOperators<T, TOther, TResult> => value / divisor;

    private static T Max<T>(T left, T right) where T : IComparisonOperators<T, T, bool> => left >= right ? left : right;

    private static bool Same<T>(T left, T right) where T : IEqualityOperators<T, T, bool> => left == right;

    [Fact]
    public void Money()
    {
        Assert.Equal(new Money(3.5m), Sum(new Money(0m), new Money(1.25m), new Money(2.25m)));
        Assert.Equal(new Money(-1m), Difference(new Money(1m), new Money(2m)));
        Assert.Equal(new Money(-2m), Negate(new Money(2m)));
        Assert.Equal(new Money(5m), Scale<Money, decimal, Money>(new Money(2m), 2.5m));
        Assert.Equal(new Money(0.5m), Divide<Money, decimal, Money>(new Money(2m), 4m));
        Assert.Equal(new Money(2m), Max(new Money(-3m), new Money(2m)));
    }

    [Fact]
    public void Price()
    {
        Assert.Equal(new Price(3.5m), Sum(new Price(0m), new Price(1.25m), new Price(2.25m)));
        Assert.Equal(new Price(1m), Difference(new Price(3m), new Price(2m)));
        Assert.Equal(new Price(5m), Scale<Price, decimal, Price>(new Price(2m), 2.5m));
        Assert.Equal(new Price(0.5m), Divide<Price, decimal, Price>(new Price(2m), 4m));
        Assert.Equal(new Price(2m), Max(new Price(1m), new Price(2m)));
    }

    [Fact]
    public void FileSize()
    {
        var kb = Extensions.FileSize.FromBytes(1024);

        Assert.Equal(Extensions.FileSize.FromBytes(3072), Sum(Extensions.FileSize.Zero, kb, kb, kb));
        Assert.Equal(Extensions.FileSize.FromBytes(1024), Difference(Extensions.FileSize.FromBytes(2048), kb));
        Assert.Equal(Extensions.FileSize.FromBytes(4096), Scale<FileSize, long, FileSize>(kb, 4L));
        Assert.Equal(Extensions.FileSize.FromBytes(1536), Scale<FileSize, double, FileSize>(kb, 1.5));
        Assert.Equal(Extensions.FileSize.FromBytes(512), Divide<FileSize, long, FileSize>(kb, 2L));
        Assert.Equal(0.5, Divide<FileSize, FileSize, double>(Extensions.FileSize.FromBytes(512), kb));
        Assert.Equal(kb, Max(Extensions.FileSize.FromBytes(1), kb));
    }

    [Fact]
    public void Percent()
    {
        Assert.Equal(new Percent(30m), Sum(Extensions.Percent.Zero, new Percent(10m), new Percent(20m)));
        Assert.Equal(new Percent(-5m), Difference(new Percent(10m), new Percent(15m)));
        Assert.Equal(new Percent(-10m), Negate(new Percent(10m)));
        Assert.Equal(new Percent(23m), Max(new Percent(8m), new Percent(23m)));
    }

    [Fact]
    public void Color()
    {
        Assert.True(Same(Extensions.Color.FromRgb(1, 2, 3), Extensions.Color.FromRgb(1, 2, 3)));
        Assert.False(Same(Extensions.Color.FromRgb(1, 2, 3), Extensions.Color.FromRgb(3, 2, 1)));
    }
}
