using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace Coworkee.Widgets.Server.Tests;

/// <summary>
/// The proof-of-work solver lives twice: the auth server's worker file and cw.js's powSolve (cw.js makes its blob worker from it; the two hosts
/// share no script). The SHA-256 and the search must stay the same in both.
/// </summary>
public sealed partial class ProofOfWorkSolverSourceTests
{
    [Fact]
    public void The_auth_server_worker_and_cw_js_solve_with_the_same_code()
    {
        var worker = Solver(Read("src/Coworkee.AuthServer/Assets/pow-worker.js"));
        var cw = Solver(Read("src/Coworkee.Widgets.Server/Assets/cw.js"));

        worker.Length.ShouldBeGreaterThan(1000);
        cw.ShouldBe(worker);
    }

    // from the constants to the hash test of a number, without comments and whitespace; only the loop bounds and how the number is answered differ
    private static string Solver(string source)
    {
        var start = source.IndexOf("const k = [], h0 = [];", StringComparison.Ordinal);
        var end = source.IndexOf("if (h[0] === want[0] && h.every((v, i) => v === want[i]))", start, StringComparison.Ordinal);
        start.ShouldBeGreaterThan(-1);
        end.ShouldBeGreaterThan(start);
        var code = Comment().Replace(source[start..end], "");
        code = Whitespace().Replace(code, "");
        // the search loops: for (let n = 0; n <= c.maxnumber; n++) in the worker, for (let n = from; n <= to; n++) in cw.js
        return Loop().Replace(code, "for(letn=;n<=;n++)");
    }

    private static string Read(string path, [CallerFilePath] string self = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(self)!, "..", "..", path));

    [GeneratedRegex(@"//[^\n]*")]
    private static partial Regex Comment();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    [GeneratedRegex(@"for\(letn=[^;]+;n<=[^;]+;n\+\+\)")]
    private static partial Regex Loop();
}
