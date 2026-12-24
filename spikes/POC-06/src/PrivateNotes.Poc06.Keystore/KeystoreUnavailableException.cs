namespace PrivateNotes.Poc06.Keystore;

/// <summary>Thrown when no usable OS keystore is available or a protector
/// operation fails. Messages never contain key material.</summary>
public sealed class KeystoreUnavailableException : Exception
{
    public KeystoreUnavailableException(string message) : base(message) { }
    public KeystoreUnavailableException(string message, Exception inner) : base(message, inner) { }
}
