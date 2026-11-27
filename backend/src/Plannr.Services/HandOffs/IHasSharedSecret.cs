namespace Plannr.Services.HandOffs;

/// <summary>
/// Options that carry the shared secret: the server's HandOffOptions and the
/// worker's WorkerOptions. Each program registers its options as this too, so
/// <see cref="SharedSecretFilter"/> reads the secret from whichever program
/// it's running in.
/// </summary>
public interface IHasSharedSecret
{
    string Secret { get; }
}
