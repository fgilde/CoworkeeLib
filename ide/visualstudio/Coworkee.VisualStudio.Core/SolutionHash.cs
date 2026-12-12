using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Coworkee.VisualStudio.Core
{
    /// <summary>A short stable name per solution folder (the WebView2 profile folder per solution).</summary>
    public static class SolutionHash
    {
        public static string Of(string solutionDirectory)
        {
            var path = Path.GetFullPath(solutionDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).ToLowerInvariant();
            using (var sha = SHA256.Create())
            {
                var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(path));
                var text = new StringBuilder();
                for (var i = 0; i < 8; i++)
                {
                    text.Append(hash[i].ToString("x2"));
                }

                return text.ToString();
            }
        }
    }
}
