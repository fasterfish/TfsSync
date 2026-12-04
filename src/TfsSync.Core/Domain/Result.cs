namespace TfsSync.Core.Domain;

/// <summary>
/// Factory methods for creating <see cref="Result{T}"/> instances.
/// </summary>
public static class Result
{
    /// <summary>
    /// Creates a successful result carrying <paramref name="value"/>.
    /// </summary>
    /// <typeparam name="T">The type of the result value.</typeparam>
    /// <param name="value">The value produced by the successful operation.</param>
    /// <returns>A successful <see cref="Result{T}"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    public static Result<T> Ok<T>(T value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new Result<T>(value, []);
    }

    /// <summary>
    /// Creates a failed result describing one or more validation issues.
    /// </summary>
    /// <typeparam name="T">The type of the result value.</typeparam>
    /// <param name="issues">The validation issues that explain the failure.</param>
    /// <returns>A failed <see cref="Result{T}"/>.</returns>
    /// <exception cref="ArgumentException"><paramref name="issues"/> is empty.</exception>
    public static Result<T> Fail<T>(IEnumerable<ValidationIssue> issues)
    {
        ArgumentNullException.ThrowIfNull(issues);

        IReadOnlyList<ValidationIssue> materialized = issues as IReadOnlyList<ValidationIssue> ?? issues.ToList();
        if (materialized.Count == 0)
        {
            throw new ArgumentException("A failed result must contain at least one validation issue.", nameof(issues));
        }

        return new Result<T>(default, materialized);
    }
}

/// <summary>
/// Represents the outcome of an operation that either produced a value or failed with validation issues.
/// </summary>
/// <typeparam name="T">The type of the result value.</typeparam>
public sealed class Result<T>
{
    private readonly T? _value;

    internal Result(T? value, IReadOnlyList<ValidationIssue> issues)
    {
        _value = value;
        Issues = issues;
        IsSuccess = issues.Count == 0;
    }

    /// <summary>
    /// Gets a value indicating whether the operation succeeded.
    /// </summary>
    public bool IsSuccess { get; }

    /// <summary>
    /// Gets a value indicating whether the operation failed.
    /// </summary>
    public bool IsFailure => !IsSuccess;

    /// <summary>
    /// Gets the validation issues produced by the operation; empty when the operation succeeded.
    /// </summary>
    public IReadOnlyList<ValidationIssue> Issues { get; }

    /// <summary>
    /// Gets the value produced by the operation.
    /// </summary>
    /// <exception cref="InvalidOperationException">The operation failed and has no value.</exception>
    public T Value => IsSuccess
        ? _value!
        : throw new InvalidOperationException("Cannot access the value of a failed result.");
}
