using System.Security.Cryptography;
using System.Text;

namespace Plannr.Services.HandOffs;

/// <summary>
/// Guards the private endpoints the API and the worker call on each other
/// (/internal/...). Both programs are configured with the same long random
/// value; every internal request carries it in <see cref="HeaderName"/>,
/// and the receiver refuses a request without it. It never goes in a
/// committed file (D13): user-secrets locally, SSM on AWS.
/// </summary>
public static class SharedSecret
{
    public const string HeaderName = "X-Plannr-Internal-Secret";

    /// <summary>The shortest secret either program accepts at startup.</summary>
    public const int MinimumLength = 32;

    /// <summary>
    /// True when <paramref name="presented"/> is exactly <paramref name="expected"/>.
    /// Compared in constant time: an ordinary == stops at the first wrong
    /// character, so how long it takes to say "no" would leak how much of a
    /// guess was right.
    /// </summary>
    public static bool Matches(string? presented, string expected)
    {
        // An unset secret must never match, not even an empty header.
        if (string.IsNullOrEmpty(presented) || string.IsNullOrEmpty(expected))
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(presented), Encoding.UTF8.GetBytes(expected));
    }
}
