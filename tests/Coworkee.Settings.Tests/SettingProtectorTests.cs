using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.Repositories;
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
    public void A_key_missing_from_the_ring_is_logged_as_an_error_that_names_the_cause()
    {
        // two processes whose key rings each hold only their own key, as after a first start of both on an empty key store
        var written = new SettingProtector(OwnKeyRing(), NullLogger<SettingProtector>.Instance).Protect("sk-test");
        var logger = new RecordingLogger();

        new SettingProtector(OwnKeyRing(), logger).Unprotect(written).ShouldBeNull();

        var (level, message) = logger.Entries.ShouldHaveSingleItem();
        level.ShouldBe(LogLevel.Error);
        message.ShouldContain("key ring is out of sync");
        message.ShouldContain("restart this service");
    }

    [Fact]
    public void A_damaged_secret_stays_a_warning()
    {
        var logger = new RecordingLogger();

        new SettingProtector(new EphemeralDataProtectionProvider(), logger).Unprotect("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA").ShouldBeNull();

        logger.Entries.ShouldHaveSingleItem().Level.ShouldBe(LogLevel.Warning);
    }

    private static IDataProtectionProvider OwnKeyRing()
    {
        var services = new ServiceCollection();
        services.AddDataProtection().SetApplicationName("Coworkee");
        services.Configure<KeyManagementOptions>(o => o.XmlRepository = new MemoryKeys());
        return services.BuildServiceProvider().GetRequiredService<IDataProtectionProvider>();
    }

    private sealed class MemoryKeys : IXmlRepository
    {
        private readonly List<XElement> _keys = [];

        public IReadOnlyCollection<XElement> GetAllElements() => [.. _keys];

        public void StoreElement(XElement element, string friendlyName) => _keys.Add(element);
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
