using System.Security.Cryptography;
using NemoPc.Core.Storage;

namespace NemoLinux;

internal sealed class LinuxKeyringSecretProtector : ISecretProtector, IDisposable
{
    private readonly string _masterKeyId;
    private readonly string _purpose;
    private readonly ISecretStore _secrets;
    private readonly object _gate = new();
    private byte[]? _key;

    public LinuxKeyringSecretProtector() : this(new SecretToolSecretStore(), "ecoledirecte-master-key", "EcoleDirecte") { }

    internal LinuxKeyringSecretProtector(ISecretStore secrets, string masterKeyId = "ecoledirecte-master-key", string purpose = "EcoleDirecte")
    {
        _secrets = secrets;
        _masterKeyId = masterKeyId;
        _purpose = purpose;
    }

    public void EnsureReady() => _ = GetKey(createIfMissing: true);

    public byte[] Protect(byte[] plain)
    {
        var key = GetKey(createIfMissing: true);
        var nonce = RandomNumberGenerator.GetBytes(12);
        var cipher = new byte[plain.Length];
        var tag = new byte[16];
        using (var aes = new AesGcm(key, tag.Length)) aes.Encrypt(nonce, plain, cipher, tag);
        return [.. nonce, .. tag, .. cipher];
    }

    public byte[] Unprotect(byte[] protectedData)
    {
        if (protectedData.Length < 28) throw new CryptographicException($"Données {_purpose} chiffrées invalides.");
        var key = GetKey(createIfMissing: false);
        var plain = new byte[protectedData.Length - 28];
        using (var aes = new AesGcm(key, 16))
            aes.Decrypt(protectedData.AsSpan(0, 12), protectedData.AsSpan(28), protectedData.AsSpan(12, 16), plain);
        return plain;
    }

    private byte[] GetKey(bool createIfMissing)
    {
        lock (_gate)
        {
            if (_key is not null) return _key;
            try
            {
                var existing = Convert.FromBase64String(_secrets.Lookup(_masterKeyId));
                if (existing.Length != 32) throw new CryptographicException($"La clé {_purpose} du trousseau Linux est invalide.");
                return _key = existing;
            }
            catch (InvalidOperationException) when (createIfMissing)
            {
                var created = RandomNumberGenerator.GetBytes(32);
                _secrets.Store(_masterKeyId, Convert.ToBase64String(created));
                return _key = created;
            }
            catch (InvalidOperationException ex)
            {
                throw new CryptographicException($"La clé {_purpose} est absente ou inaccessible dans le trousseau Linux.", ex);
            }
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_key is not null) CryptographicOperations.ZeroMemory(_key);
            _key = null;
        }
    }
}
