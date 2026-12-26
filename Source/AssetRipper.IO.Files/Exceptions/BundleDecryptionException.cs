namespace AssetRipper.IO.Files.Exceptions;

public sealed class BundleDecryptionException : Exception
{
	public BundleDecryptionException(string message) : base(message) { }
}
