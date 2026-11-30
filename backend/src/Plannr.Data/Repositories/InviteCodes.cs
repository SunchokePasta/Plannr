using System.Security.Cryptography;
using Plannr.Data.Entities;

namespace Plannr.Data.Repositories;

/// <summary>
/// Invite codes (R3): 8 characters from 31 that can't be mistaken for each
/// other (no 0/O, 1/I/L), about 852 billion codes in all.
/// </summary>
public static class InviteCodes
{
    public const string Characters = "23456789ABCDEFGHJKMNPQRSTUVWXYZ";

    /// <summary>
    /// A new code. RandomNumberGenerator is the operating system's
    /// cryptographic generator: unlike Random, seeing some codes doesn't
    /// help anyone guess others.
    /// </summary>
    public static string NewCode() => RandomNumberGenerator.GetString(Characters, Group.InviteCodeLength);

    /// <summary>What was typed, as codes are stored: capitals, without spaces or dashes.</summary>
    public static string Normalise(string typed) =>
        string.Concat(typed.Where(c => !char.IsWhiteSpace(c) && c != '-')).ToUpperInvariant();
}
