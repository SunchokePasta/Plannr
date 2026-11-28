using Plannr.Services.Options;

namespace Plannr.Data.Options;

/// <summary>
/// Where the database is. The connection string holds a password, so it
/// comes from user-secrets locally and SSM on AWS, never a committed file
/// (D13).
/// </summary>
public sealed class DatabaseOptions : AppOptionsBase
{
    public const string SectionName = "Database";

    public string ConnectionString { get; set; } = string.Empty;

    /// <summary>The MySQL version the SQL is written for: the laptop's MySQL80 by default; set it to the server's version on AWS.</summary>
    public string MySqlVersion { get; set; } = "8.0.46";

    public override void Validate()
    {
        if (string.IsNullOrWhiteSpace(ConnectionString))
        {
            throw new InvalidOperationException(
                $"{SectionName}:{nameof(ConnectionString)} must be set (dotnet user-secrets locally; see docs/guides/server.md).");
        }

        if (!Version.TryParse(MySqlVersion, out _))
        {
            throw new InvalidOperationException($"{SectionName}:{nameof(MySqlVersion)} must be a version such as 8.0.46, not '{MySqlVersion}'.");
        }
    }
}
