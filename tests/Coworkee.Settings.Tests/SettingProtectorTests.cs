using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.KeyManagement.Internal;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Coworkee.Settings.Tests;

public sealed class SettingProtectorTests
{
    [Fact]
    public void A_secret_of_another_key_ring_reads_as_unset()
    {
        var written = new SettingProtector(new EphemeralDataProtectionProvider(), NullLogger<SettingProtector>.Instance).Protect("sk-test");
        var current = new SettingProtector(new EphemeralDataProtectionProvider(), NullLogger<SettingProtector>.Instance);

        current.Unprotect(written).ShouldBeNull();
    }

    [Fact]
    public void A_secret_of_the_same_key_ring_reads_back()
    {
        var protector = new SettingProtector(new EphemeralDataProtectionProvider(), NullLogger<SettingProtector>.Instance);

        protector.Unprotect(protector.Protect("sk-test")).ShouldBe("sk-test");
    }

    [Fact]
    public void A_key_the_storage_has_but_the_ring_not_yet_asks_for_a_restart()
    {
        // two processes on one key store whose first starts overlapped: the reader's ring holds only its own key (past the few minutes after a start in
        // which Data Protection reloads the ring on a miss), the storage both
        var writerKeys = new MemoryKeys();
        var written = new SettingProtector(OwnKeyRing(writerKeys).GetRequiredService<IDataProtectionProvider>(), NullLogger<SettingProtector>.Instance).Protect("sk-test");
        var reader = OwnKeyRing(new MemoryKeys());
        var storage = new MemoryKeys();
        writerKeys.CopyTo(storage);
        var process = new ServiceCollection()
            .AddSingleton(reader.GetRequiredService<IKeyRingProvider>())
            .AddSingleton(OwnKeyRing(storage).GetRequiredService<IKeyManager>())
            .BuildServiceProvider();
        var logger = new RecordingLogger();

        new SettingProtector(reader.GetRequiredService<IDataProtectionProvider>(), logger, process).Unprotect(written).ShouldBeNull();

        var (level, message) = logger.Entries.ShouldHaveSingleItem();
        level.ShouldBe(LogLevel.Error);
        message.ShouldContain("key ring is out of sync");
        message.ShouldContain("restart this service");
        message.ShouldNotContain("do not share");
    }

    [Fact]
    public void A_key_the_storage_does_not_have_names_the_shared_storage()
    {
        var written = new SettingProtector(OwnKeyRing(new MemoryKeys()).GetRequiredService<IDataProtectionProvider>(), NullLogger<SettingProtector>.Instance).Protect("sk-test");
        var reader = OwnKeyRing(new MemoryKeys());
        var logger = new RecordingLogger();

        new SettingProtector(reader.GetRequiredService<IDataProtectionProvider>(), logger, reader).Unprotect(written).ShouldBeNull();

        var (level, message) = logger.Entries.ShouldHaveSingleItem();
        level.ShouldBe(LogLevel.Error);
        message.ShouldContain("do not share the key storage");
        message.ShouldNotContain("restart this service");
    }

    [Fact]
    public void A_damaged_secret_of_a_known_key_stays_a_warning()
    {
        var services = OwnKeyRing(new MemoryKeys());
        var provider = services.GetRequiredService<IDataProtectionProvider>();
        var damaged = WebEncoders.Base64UrlDecode(new SettingProtector(provider, NullLogger<SettingProtector>.Instance, services).Protect("sk-test"));
        damaged[^1] ^= 0xFF;
        var logger = new RecordingLogger();

        new SettingProtector(provider, logger, services).Unprotect(WebEncoders.Base64UrlEncode(damaged)).ShouldBeNull();

        logger.Entries.ShouldHaveSingleItem().Level.ShouldBe(LogLevel.Warning);
    }

    [Fact]
    public void A_damaged_secret_stays_a_warning()
    {
        var logger = new RecordingLogger();

        new SettingProtector(new EphemeralDataProtectionProvider(), logger).Unprotect("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA").ShouldBeNull();

        logger.Entries.ShouldHaveSingleItem().Level.ShouldBe(LogLevel.Warning);
    }

    [Fact]
    public void A_key_storage_that_fails_leaves_the_secret_unset_and_is_asked_once()
    {
        // a database blip or an unreadable key element while naming the cause must not turn the read into a failure, nor be retried on every read
        var written = new SettingProtector(OwnKeyRing(new MemoryKeys()).GetRequiredService<IDataProtectionProvider>(), NullLogger<SettingProtector>.Instance).Protect("sk-test");
        var reader = OwnKeyRing(new MemoryKeys());
        var storage = new FailingKeyManager();
        var process = new ServiceCollection()
            .AddSingleton(reader.GetRequiredService<IKeyRingProvider>())
            .AddSingleton<IKeyManager>(storage)
            .BuildServiceProvider();
        var logger = new RecordingLogger();
        var protector = new SettingProtector(reader.GetRequiredService<IDataProtectionProvider>(), logger, process);

        protector.Unprotect(written).ShouldBeNull();
        protector.Unprotect(written).ShouldBeNull();

        storage.Reads.ShouldBe(1);
        logger.Entries.Where(e => e.Level >= LogLevel.Warning).Select(e => e.Level).ShouldBe([LogLevel.Warning, LogLevel.Warning]);
    }

    private static ServiceProvider OwnKeyRing(MemoryKeys keys)
    {
        var services = new ServiceCollection();
        services.AddDataProtection().SetApplicationName("Coworkee");
        services.Configure<KeyManagementOptions>(o => o.XmlRepository = keys);
        return services.BuildServiceProvider();
    }

    private sealed class MemoryKeys : IXmlRepository
    {
        private readonly List<XElement> _keys = [];

        public IReadOnlyCollection<XElement> GetAllElements() => [.. _keys];

        public void StoreElement(XElement element, string friendlyName) => _keys.Add(element);

        public void CopyTo(MemoryKeys other) => other._keys.AddRange(_keys);
    }

    private sealed class FailingKeyManager : IKeyManager
    {
        public int Reads { get; private set; }

        public IReadOnlyCollection<IKey> GetAllKeys()
        {
            Reads++;
            throw new InvalidOperationException("key storage unavailable");
        }

        public IKey CreateNewKey(DateTimeOffset activationDate, DateTimeOffset expirationDate) => throw new NotSupportedException();

        public CancellationToken GetCacheExpirationToken() => CancellationToken.None;

        public void RevokeKey(Guid keyId, string? reason = null) => throw new NotSupportedException();

        public void RevokeAllKeys(DateTimeOffset revocationDate, string? reason = null) => throw new NotSupportedException();
    }

    private sealed class RecordingLogger : ILogger<SettingProtector>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, formatter(state, exception)));
    }
}
