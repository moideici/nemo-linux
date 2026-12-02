using System.Text;
using NemoLinux;

namespace NemoLinux.Tests;

public sealed class LinuxKeyringSecretProtectorTests
{
    [Fact]
    public void Protect_encrypts_account_data_with_key_kept_in_the_keyring()
    {
        var secrets = new FakeSecretStore();
        var account = Encoding.UTF8.GetBytes("student-id|highly-private-password");
        byte[] ciphertext;
        using (var protector = new LinuxKeyringSecretProtector(secrets)) ciphertext = protector.Protect(account);

        Assert.DoesNotContain("highly-private-password", Encoding.UTF8.GetString(ciphertext), StringComparison.Ordinal);
        Assert.Single(secrets.Items);
        using var restartedProtector = new LinuxKeyringSecretProtector(secrets);
        Assert.Equal(account, restartedProtector.Unprotect(ciphertext));
    }

    [Fact]
    public void Unprotect_rejects_data_when_the_keyring_key_is_missing()
    {
        using var protector = new LinuxKeyringSecretProtector(new FakeSecretStore());

        Assert.Throws<System.Security.Cryptography.CryptographicException>(() => protector.Unprotect(new byte[32]));
    }

    private sealed class FakeSecretStore : ISecretStore
    {
        public Dictionary<string, string> Items { get; } = new(StringComparer.Ordinal);
        public void Store(string id, string value) => Items.Add(id, value);
        public string Lookup(string id) => Items.TryGetValue(id, out var value) ? value : throw new InvalidOperationException("missing secret");
        public void Clear(string id) => Items.Remove(id);
    }
}
