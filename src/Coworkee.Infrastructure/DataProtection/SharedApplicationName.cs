using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Coworkee.Infrastructure.DataProtection;

/// <summary>
/// The application name of the shared key ring, <c>Coworkee</c>, in every host. A library may name the app too, and the last name registered wins:
/// Elsa's SAS tokens (the API of an app with Elsa workflows) name it "Elsa Workflows". The API then protected under another name than the migrations
/// and the auth server, and neither side could read the other's payloads ("The payload was invalid"): the secret of a webhook endpoint the
/// migrations provision, secret settings saved in one service and read in another. The name is set again after every other configuration, and
/// what the API protected under Elsa's name before still reads.
/// </summary>
internal static class SharedApplicationName
{
    public const string Name = "Coworkee";

    // what Elsa.SasTokens sets (SasTokensFeature.ConfigureDataProtectionBuilder)
    private const string Elsa = "Elsa Workflows";

    public static void Add(IServiceCollection services)
    {
        services.AddDataProtection().SetApplicationName(Name);
        if (services.Any(d => d.ServiceType == typeof(LegacyMarker)))
        {
            return;
        }

        services.AddSingleton<LegacyMarker>();
        services.PostConfigure<DataProtectionOptions>(options => options.ApplicationDiscriminator = Name);
        // the provider AddDataProtection registers, once with this name and once with Elsa's, both on the key ring of this process
        var create = services.Last(d => d.ServiceType == typeof(IDataProtectionProvider)).ImplementationFactory!;
        services.Replace(ServiceDescriptor.Singleton<IDataProtectionProvider>(provider => new ReadingLegacy(
            (IDataProtector)create(provider), (IDataProtector)create(new NamedAs(provider, Elsa)))));
    }

    private sealed class LegacyMarker;

    private sealed class NamedAs(IServiceProvider services, string name) : IServiceProvider
    {
        private readonly IOptions<DataProtectionOptions> _options = Options.Create(new DataProtectionOptions { ApplicationDiscriminator = name });

        public object? GetService(Type serviceType) => serviceType == typeof(IOptions<DataProtectionOptions>) ? _options : services.GetService(serviceType);
    }

    /// <summary>Protects under the shared name; unprotects a payload of the old name when the shared one cannot read it.</summary>
    private sealed class ReadingLegacy(IDataProtector current, IDataProtector legacy) : IDataProtector
    {
        public IDataProtector CreateProtector(string purpose) => new ReadingLegacy(current.CreateProtector(purpose), legacy.CreateProtector(purpose));

        public byte[] Protect(byte[] plaintext) => current.Protect(plaintext);

        public byte[] Unprotect(byte[] protectedData)
        {
            byte[]? old = null;
            try
            {
                return current.Unprotect(protectedData);
            }
            catch (CryptographicException) when (TryLegacy(protectedData, out old))
            {
                return old!;
            }
        }

        private bool TryLegacy(byte[] protectedData, out byte[]? plaintext)
        {
            try
            {
                plaintext = legacy.Unprotect(protectedData);
                return true;
            }
            catch (CryptographicException)
            {
                plaintext = null;
                return false;
            }
        }
    }
}
