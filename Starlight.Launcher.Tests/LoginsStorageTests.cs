using System.Security.Cryptography;
using Robust.Launcher.Api.Models;
using Robust.Launcher.Api.Models.Data;
using Starlight.Launcher.Services.Settings;
using Starlight.Launcher.UI.Models.Settings;

namespace Starlight.Launcher.Tests;

public sealed class LoginsStorageTests : IDisposable
{
    private readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory("logins-storage-");
    private readonly KeyProvider _keys = new();

    private string _path => Path.Combine(_dir.FullName, "logins.json");

    public void Dispose() => _dir.Delete(true);

    private SettingsService Create() => TestSettings.Create(_dir, new AppSettings { SaveIntervalMs = 600_000 }, _keys);

    private static LoginInfo Login(string name, string token = "token") => new()
    {
        UserId = Guid.NewGuid(),
        Username = name,
        Token = new LoginToken { Token = token },
    };

    private async Task Store(params LoginInfo[] logins)
    {
        await using var settings = Create();
        await settings.InitializeLoginsAsync();
        foreach (var login in logins)
            settings.UpdateLogin(login);

        await settings.SaveLoginsNowAsync();
    }

    private async Task<string[]> ReadStored()
    {
        await using var settings = Create();
        await settings.InitializeLoginsAsync();
        return [.. settings.GetLogins().Values.Select(l => $"{l.Username}:{l.Token?.Token}").Order(StringComparer.Ordinal)];
    }

    [Fact]
    public async Task Logins_SurviveRestart_AndAreEncrypted()
    {
        await Store(Login("user", "very-secret"));

        Assert.DoesNotContain("very-secret", await File.ReadAllTextAsync(_path, TestContext.Current.CancellationToken));
        Assert.Equal(["user:very-secret"], await ReadStored());
    }

    [Fact]
    public async Task UnavailableKey_KeepsStoredLogins_AndMergesNewOnesLater()
    {
        await Store(Login("stored"));
        var before = await File.ReadAllBytesAsync(_path, TestContext.Current.CancellationToken);

        _keys.Available = false;
        await using (var settings = Create())
        {
            await settings.InitializeLoginsAsync();
            settings.UpdateLogin(Login("new"));
            await settings.SaveLoginsNowAsync();

            Assert.True(settings.AreLoginsUnsaved);
            Assert.Equal(before, await File.ReadAllBytesAsync(_path, TestContext.Current.CancellationToken));

            _keys.Available = true;
            await settings.RetryLoginsAsync();
            Assert.False(settings.AreLoginsUnsaved);
        }

        Assert.Equal(["new:token", "stored:token"], await ReadStored());
    }

    [Fact]
    public async Task LoginRemovedBeforeLoad_DoesNotComeBack()
    {
        var removed = Login("removed");
        await Store(removed, Login("kept"));

        await using (var settings = Create())
        {
            settings.RemoveLogin(removed.UserId);
            await settings.InitializeLoginsAsync();
            await settings.SaveLoginsNowAsync();
        }

        Assert.Equal(["kept:token"], await ReadStored());
    }

    [Fact]
    public async Task SaveBeforeLoad_DoesNotEraseLogins()
    {
        await Store(Login("user"));

        await using (var settings = Create())
            await settings.SaveLoginsNowAsync();

        Assert.Equal(["user:token"], await ReadStored());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UnreadableLogins_AreBackedUp_AndPlayerIsTold(bool wrongKey)
    {
        await Store(Login("user"));
        if (wrongKey)
            _keys.Key = RandomNumberGenerator.GetBytes(32);
        else
            await File.WriteAllTextAsync(_path, "{ broken", TestContext.Current.CancellationToken);

        var before = await File.ReadAllBytesAsync(_path, TestContext.Current.CancellationToken);

        await using var settings = Create();
        var told = false;
        settings.LoginsUnrecoverable += () => told = true;
        await settings.InitializeLoginsAsync();

        Assert.True(told);
        Assert.Empty(settings.GetLogins());
        var backup = Assert.Single(Directory.GetFiles(_dir.FullName, "logins.json.*"));
        Assert.Equal(before, await File.ReadAllBytesAsync(backup, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task RemovedLogin_IsNotRevivedByTokenRefresh()
    {
        await using var settings = Create();
        await settings.InitializeLoginsAsync();
        var login = Login("user");
        settings.UpdateLogin(login);
        settings.RemoveLogin(login.UserId);

        Assert.False(await settings.UpdateLoginAtomicAsync(login, _ => Assert.Fail("Login is gone")));
        Assert.Empty(settings.GetLogins());
    }

    private sealed class KeyProvider : ILoginKeyProvider
    {
        public byte[] Key { get; set; } = RandomNumberGenerator.GetBytes(32);
        public bool Available { get; set; } = true;

        public Task<byte[]> GetOrCreateKeyAsync(string keyPath)
            => Available ? Task.FromResult(Key) : Task.FromException<byte[]>(new InvalidOperationException("Keyring is locked"));
    }
}
