using System;
using System.Collections.Generic;
using System.Threading.Tasks;

internal static class TestAssert
{
    public static void Equal<T>(T expected, T actual, string name)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new InvalidOperationException($"{name}: expected {expected}, got {actual}");
    }

    public static void Sequence<T>(IReadOnlyList<T> expected, IReadOnlyList<T> actual, string name)
    {
        Equal(expected.Count, actual.Count, $"{name} count");
        for (int i = 0; i < expected.Count; i++)
            Equal(expected[i], actual[i], $"{name}[{i}]");
    }

    public static async Task ThrowsAsync<TException>(Func<Task> action, string name)
        where TException : Exception
    {
        try
        {
            await action();
        }
        catch (TException)
        {
            return;
        }

        throw new InvalidOperationException($"{name}: expected {typeof(TException).Name}");
    }

    public static void Contains(string text, string expected, string name)
    {
        if (!text.Contains(expected, StringComparison.Ordinal))
            throw new InvalidOperationException($"{name}: missing {expected}");
    }

    public static void DoesNotContain(string text, string unexpected, string name)
    {
        if (text.Contains(unexpected, StringComparison.Ordinal))
            throw new InvalidOperationException($"{name}: unexpectedly contained {unexpected}");
    }
}
