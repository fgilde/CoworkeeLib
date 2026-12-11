using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Coworkee.Account.Captcha;
using Coworkee.Contracts.Captcha;
using Coworkee.Testing;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Account.Tests;

/// <summary>The self-hosted proof of work through the configuration and verification paths of every other provider, without asking anybody.</summary>
public sealed partial class CaptchaTests
{
    private async Task<Guid> CreateProofOfWorkAsync(int? difficulty = 2_000)
    {
        var response = await Admin.PostAsJsonAsync(Url, new CaptchaProviderRequest("Own", CaptchaProviderType.ProofOfWork, "", Difficulty: difficulty), Ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<Guid>(Ct);
    }

    private Task<string?> StoredKeyAsync(Guid id) =>
        app.InScopeAsync(null, null, async sp => (await sp.GetRequiredService<CaptchaProviders>().FindAsync(id, Ct))?.SecretKey);

    [Fact]
    public async Task Proof_of_work_needs_no_keys_and_keeps_the_key_it_generates_without_showing_it()
    {
        var id = await CreateProofOfWorkAsync(5_000);
        var key = await StoredKeyAsync(id);

        key.ShouldNotBeNullOrEmpty();
        var list = await Admin.GetStringAsync(Url, Ct);
        list.ShouldNotContain(key);
        JsonSerializer.Deserialize<List<CaptchaProviderDto>>(list, JsonSerializerOptions.Web)!.Single()
            .ShouldBe(new CaptchaProviderDto(id, "Own", CaptchaProviderType.ProofOfWork, "", true, null, true, 5_000));

        // typed keys are ignored, the generated one stays
        (await Admin.PutAsJsonAsync($"{Url}/{id}", new CaptchaProviderRequest("Own", CaptchaProviderType.ProofOfWork, "typed-site", "typed-secret", 0.9, Difficulty: 8_000), Ct))
            .EnsureSuccessStatusCode();
        (await StoredKeyAsync(id)).ShouldBe(key);
        (await Admin.GetFromJsonAsync<List<CaptchaProviderDto>>(Url, Ct))!.Single()
            .ShouldBe(new CaptchaProviderDto(id, "Own", CaptchaProviderType.ProofOfWork, "", true, null, true, 8_000));

        // another type needs its own secret key; back to the proof of work generates a new key instead of signing with the provider's secret
        (await Admin.PutAsJsonAsync($"{Url}/{id}", new CaptchaProviderRequest("Own", CaptchaProviderType.Turnstile, "site-key"), Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Admin.PutAsJsonAsync($"{Url}/{id}", Request(CaptchaProviderType.Turnstile), Ct)).EnsureSuccessStatusCode();
        (await StoredKeyAsync(id)).ShouldBe(Secret);
        (await Admin.PutAsJsonAsync($"{Url}/{id}", new CaptchaProviderRequest("Own", CaptchaProviderType.ProofOfWork, ""), Ct)).EnsureSuccessStatusCode();
        (await StoredKeyAsync(id)).ShouldNotBeOneOf(key, Secret, null, "");
        (await Admin.GetFromJsonAsync<List<CaptchaProviderDto>>(Url, Ct))!.Single().Difficulty.ShouldBeNull();
    }

    [Theory]
    [InlineData(CaptchaSettings.MinDifficulty - 1)]
    [InlineData(CaptchaSettings.MaxDifficulty + 1)]
    public async Task A_difficulty_out_of_range_is_refused(int difficulty) =>
        (await Admin.PostAsJsonAsync(Url, new CaptchaProviderRequest("Own", CaptchaProviderType.ProofOfWork, "", Difficulty: difficulty), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);

    [Fact]
    public async Task The_page_gets_a_fresh_puzzle_with_the_configured_difficulty_and_no_script()
    {
        await UseAsync(CaptchaSettings.SignIn, await CreateProofOfWorkAsync(3_000));

        var challenge = (await ChallengeAsync(CaptchaUse.SignIn))!;
        var again = (await ChallengeAsync(CaptchaUse.SignIn))!;

        challenge.Type.ShouldBe(CaptchaProviderType.ProofOfWork);
        challenge.ScriptUrl.ShouldBeEmpty();
        challenge.Info.ResponseField.ShouldBe("pow-captcha-response");
        challenge.Info.ScriptSources.Concat(challenge.Info.FrameSources).Concat(challenge.Info.ConnectSources).Concat(challenge.Info.StyleSources).ShouldBeEmpty();
        challenge.ProofOfWork!.MaxNumber.ShouldBe(3_000);
        challenge.ProofOfWork.Salt.ShouldEndWith("&action=login&");
        again.ProofOfWork!.Challenge.ShouldNotBe(challenge.ProofOfWork.Challenge);
        // without a difficulty: the default
        await UseAsync(CaptchaSettings.Registration, await CreateProofOfWorkAsync(null));
        (await ChallengeAsync(CaptchaUse.Registration))!.ProofOfWork!.MaxNumber.ShouldBe(CaptchaSettings.DefaultDifficulty);
    }

    [Fact]
    public async Task A_solved_puzzle_passes_once_without_asking_anybody()
    {
        await UseAsync(CaptchaSettings.SignIn, await CreateProofOfWorkAsync());
        var token = ProofOfWorkSolver.Solve((await ChallengeAsync(CaptchaUse.SignIn))!.ProofOfWork!);

        (await VerifyAsync(CaptchaUse.SignIn, token, "203.0.113.7")).ShouldBe(new CaptchaResult(true));
        (await VerifyAsync(CaptchaUse.SignIn, token, "203.0.113.7")).ShouldBe(new CaptchaResult(false, CaptchaFailures.Rejected));
        // replays stay refused with fail-open on: nothing could be unavailable
        await app.SetSettingAsync(CaptchaSettings.FailOpen, "true");
        (await VerifyAsync(CaptchaUse.SignIn, token, null)).ShouldBe(new CaptchaResult(false, CaptchaFailures.Rejected));
        (await VerifyAsync(CaptchaUse.SignIn, null, null)).ShouldBe(new CaptchaResult(false, CaptchaFailures.MissingToken));
        app.CaptchaHttp.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task Of_parallel_checks_of_one_solution_exactly_one_passes()
    {
        await UseAsync(CaptchaSettings.SignIn, await CreateProofOfWorkAsync());
        var token = ProofOfWorkSolver.Solve((await ChallengeAsync(CaptchaUse.SignIn))!.ProofOfWork!);

        var results = await Task.WhenAll(Enumerable.Range(0, 16).Select(_ => Task.Run(() => VerifyAsync(CaptchaUse.SignIn, token, null))));

        results.Count(r => r.Succeeded).ShouldBe(1);
        results.Where(r => !r.Succeeded).ShouldAllBe(r => r.Failure == CaptchaFailures.Rejected);
    }

    [Fact]
    public async Task The_used_solution_reaches_the_distributed_cache_other_instances_read()
    {
        await UseAsync(CaptchaSettings.SignIn, await CreateProofOfWorkAsync());
        var token = ProofOfWorkSolver.Solve((await ChallengeAsync(CaptchaUse.SignIn))!.ProofOfWork!);
        // two instances sharing one second level, configured like AddCoworkeeRedis: entries stay local unless they ask for it
        var redis = new RecordingDistributedCache();
        HybridCache Instance()
        {
            var services = new ServiceCollection();
            services.AddSingleton<Microsoft.Extensions.Caching.Distributed.IDistributedCache>(redis);
            services.AddHybridCache(o => o.DefaultEntryOptions = new HybridCacheEntryOptions { Flags = HybridCacheEntryFlags.DisableDistributedCache });
            return services.BuildServiceProvider().GetRequiredService<HybridCache>();
        }

        Task<CaptchaResult> VerifyOnAsync(HybridCache cache) => app.InScopeAsync(null, null, sp => new CaptchaVerifier(
            sp.GetRequiredService<CaptchaProviders>(), sp.GetRequiredService<Coworkee.Settings.ISettingProvider>(), sp.GetRequiredService<IHttpClientFactory>(),
            sp.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>(), cache, TimeProvider.System,
            sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<CaptchaVerifier>>()).VerifyAsync(CaptchaUse.SignIn, token, null, Ct));

        (await VerifyOnAsync(Instance())).ShouldBe(new CaptchaResult(true));

        // HybridCache writes the second level in the background
        for (var wait = 0; wait < 50 && !redis.Keys.Any(k => k.StartsWith("coworkee:captcha:pow:", StringComparison.Ordinal)); wait++)
        {
            await Task.Delay(100, Ct);
        }

        redis.Keys.ShouldContain(k => k.StartsWith("coworkee:captcha:pow:", StringComparison.Ordinal));
        (await VerifyOnAsync(Instance())).ShouldBe(new CaptchaResult(false, CaptchaFailures.Rejected));
    }

    /// <summary>A second level HybridCache uses (it ignores <c>MemoryDistributedCache</c>), shared by the instances of a test.</summary>
    private sealed class RecordingDistributedCache : Microsoft.Extensions.Caching.Distributed.IDistributedCache
    {
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte[]> _entries = new();

        public ICollection<string> Keys => _entries.Keys;

        public byte[]? Get(string key) => _entries.GetValueOrDefault(key);

        public Task<byte[]?> GetAsync(string key, CancellationToken token = default) => Task.FromResult(Get(key));

        public void Set(string key, byte[] value, Microsoft.Extensions.Caching.Distributed.DistributedCacheEntryOptions options) => _entries[key] = value;

        public Task SetAsync(string key, byte[] value, Microsoft.Extensions.Caching.Distributed.DistributedCacheEntryOptions options, CancellationToken token = default)
        {
            Set(key, value, options);
            return Task.CompletedTask;
        }

        public void Refresh(string key)
        {
        }

        public Task RefreshAsync(string key, CancellationToken token = default) => Task.CompletedTask;

        public void Remove(string key) => _entries.TryRemove(key, out _);

        public Task RemoveAsync(string key, CancellationToken token = default)
        {
            Remove(key);
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task A_puzzle_of_another_form_or_configuration_is_refused()
    {
        var signIn = await CreateProofOfWorkAsync();
        var other = await CreateProofOfWorkAsync();
        await UseAsync(CaptchaSettings.SignIn, signIn);
        await UseAsync(CaptchaSettings.Registration, other);
        await UseAsync(CaptchaSettings.Widgets, signIn);

        // the widgets use the same configuration, but their puzzle names their action
        var widget = ProofOfWorkSolver.Solve((await ChallengeAsync(CaptchaUse.Widget))!.ProofOfWork!);
        (await VerifyAsync(CaptchaUse.SignIn, widget, null)).ShouldBe(new CaptchaResult(false, CaptchaFailures.WrongAction));
        // another configuration signs with another key
        var registration = (await ChallengeAsync(CaptchaUse.Registration))!.ProofOfWork!;
        await UseAsync(CaptchaSettings.Registration, signIn);
        (await VerifyAsync(CaptchaUse.Registration, ProofOfWorkSolver.Solve(registration), null)).ShouldBe(new CaptchaResult(false, CaptchaFailures.Rejected));
    }

    [Fact]
    public async Task A_configuration_without_its_key_is_misconfigured_and_fail_open_decides()
    {
        var id = await CreateProofOfWorkAsync();
        await UseAsync(CaptchaSettings.SignIn, id);
        var token = ProofOfWorkSolver.Solve((await ChallengeAsync(CaptchaUse.SignIn))!.ProofOfWork!);
        // a damaged configuration: nobody may sign puzzles with an empty key
        await app.InScopeAsync(null, null, async sp =>
        {
            var providers = sp.GetRequiredService<CaptchaProviders>();
            var stored = (await providers.FindAsync(id, Ct))!;
            (await providers.SaveAsync([stored with { SecretKey = null }], Ct)).ShouldBeNull();
            return await sp.GetRequiredService<Coworkee.Infrastructure.Persistence.CoworkeeDbContext>().SaveChangesAsync(Ct);
        });
        await app.App.Services.GetRequiredService<Microsoft.Extensions.Caching.Hybrid.HybridCache>().RemoveByTagAsync(Coworkee.Settings.ISettingProvider.CacheTag, Ct);

        (await VerifyAsync(CaptchaUse.SignIn, token, null)).ShouldBe(new CaptchaResult(false, CaptchaFailures.Misconfigured));
        await app.SetSettingAsync(CaptchaSettings.FailOpen, "true");
        (await VerifyAsync(CaptchaUse.SignIn, token, null)).ShouldBe(new CaptchaResult(true, CaptchaFailures.Misconfigured));
    }

    [Fact]
    public async Task The_admin_test_takes_a_puzzle_with_the_test_action_only()
    {
        var id = await CreateProofOfWorkAsync();
        await UseAsync(CaptchaSettings.SignIn, id);
        var test = (await app.InScopeAsync(null, null, sp => sp.GetRequiredService<CaptchaVerifier>().GetTestChallengeAsync(id, Ct)))!;
        var token = ProofOfWorkSolver.Solve(test.ProofOfWork!);

        test.Action.ShouldBe(CaptchaSettings.TestAction);
        (await VerifyAsync(CaptchaUse.SignIn, token, null)).ShouldBe(new CaptchaResult(false, CaptchaFailures.WrongAction));
        (await (await Admin.PostAsJsonAsync($"{Url}/{id}/test", new CaptchaTestRequest(token), Ct)).Content.ReadFromJsonAsync<CaptchaTestResultDto>(Ct))
            .ShouldBe(new CaptchaTestResultDto(true, null, null));
        (await (await Admin.PostAsJsonAsync($"{Url}/{id}/test", new CaptchaTestRequest(token), Ct)).Content.ReadFromJsonAsync<CaptchaTestResultDto>(Ct))
            .ShouldBe(new CaptchaTestResultDto(false, CaptchaFailures.Rejected, null));
        // only a proof of work has a test puzzle
        var turnstile = await CreateAsync(CaptchaProviderType.Turnstile);
        (await app.InScopeAsync(null, null, sp => sp.GetRequiredService<CaptchaVerifier>().GetTestChallengeAsync(turnstile, Ct))).ShouldBeNull();
        app.CaptchaHttp.Requests.ShouldBeEmpty();
    }
}
