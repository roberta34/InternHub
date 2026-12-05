using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace InternHub.Api.Infrastructure.Persistence;

/// <summary>
/// SQLite stores DateTime as text without a time zone, so EF reads it back as
/// DateTimeKind.Unspecified. All InternHub dates are UTC: values are written unchanged
/// (same stored text as before) and marked as UTC when read.
/// Applied to every DateTime and DateTime? property through ConfigureConventions;
/// EF does not call converters for null values.
/// </summary>
public sealed class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(
    value => value,
    value => DateTime.SpecifyKind(value, DateTimeKind.Utc));
