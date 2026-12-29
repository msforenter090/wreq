using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Wreq.Infrastructure.Persistence;

/// <summary>
/// Stores a UTC <see cref="DateTime"/> as an INTEGER: milliseconds since 1970-01-01 UTC (Unix time).
/// Read back values have <see cref="DateTimeKind.Utc"/>. Anything finer than a millisecond is dropped.
/// </summary>
internal sealed class UnixMillisecondsConverter() : ValueConverter<DateTime, long>(
    v => new DateTimeOffset(v.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(v, DateTimeKind.Utc) : v.ToUniversalTime())
        .ToUnixTimeMilliseconds(),
    v => DateTimeOffset.FromUnixTimeMilliseconds(v).UtcDateTime);
