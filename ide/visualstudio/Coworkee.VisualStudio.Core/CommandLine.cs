using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Coworkee.VisualStudio.Core
{
    /// <summary>One Windows command line from arguments (.NET Framework's ProcessStartInfo has no ArgumentList).</summary>
    public static class CommandLine
    {
        private const char Backslash = '\\';

        public static string Join(IEnumerable<string> arguments) => string.Join(" ", arguments.Select(Quote));

        /// <summary>The argument as CommandLineToArgvW reads it back: quoted when needed, quotes and the backslashes before them escaped.</summary>
        public static string Quote(string argument)
        {
            if (argument.Length > 0 && argument.IndexOfAny(new[] { ' ', '\t', '\n', '"' }) < 0)
            {
                return argument;
            }

            var text = new StringBuilder("\"");
            var backslashes = 0;
            foreach (var c in argument)
            {
                if (c == Backslash)
                {
                    backslashes++;
                    continue;
                }

                text.Append(Backslash, c == '"' ? backslashes * 2 + 1 : backslashes);
                backslashes = 0;
                text.Append(c);
            }

            return text.Append(Backslash, backslashes * 2).Append('"').ToString();
        }
    }
}
