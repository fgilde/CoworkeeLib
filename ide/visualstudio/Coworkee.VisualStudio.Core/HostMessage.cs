using System.Collections.Generic;

namespace Coworkee.VisualStudio.Core
{
    /// <summary>A line the host (<c>coworkee ide</c>) wrote to stdout.</summary>
    public abstract class HostMessage
    {
    }

    /// <summary>The page to show; always the first line.</summary>
    public sealed class UrlMessage : HostMessage
    {
        public UrlMessage(string url) => Url = url;

        public string Url { get; }
    }

    /// <summary>Open a file in the editor, at a line when given.</summary>
    public sealed class OpenMessage : HostMessage
    {
        public OpenMessage(string path, int? line)
        {
            Path = path;
            Line = line;
        }

        public string Path { get; }

        public int? Line { get; }
    }

    /// <summary>Show a notification; level info, warning or error.</summary>
    public sealed class NotifyMessage : HostMessage
    {
        public NotifyMessage(string text, string level)
        {
            Text = text;
            Level = level;
        }

        public string Text { get; }

        public string Level { get; }
    }

    /// <summary>Files changed outside the IDE's watch: reload them.</summary>
    public sealed class ReloadSolutionMessage : HostMessage
    {
        public ReloadSolutionMessage(IReadOnlyList<string> files) => Files = files;

        public IReadOnlyList<string> Files { get; }
    }

    /// <summary>The app's Coworkee version and the newest one.</summary>
    public sealed class VersionMessage : HostMessage
    {
        public VersionMessage(string? version, string? latest)
        {
            Version = version;
            Latest = latest;
        }

        public string? Version { get; }

        public string? Latest { get; }
    }

    /// <summary>Anything else (a newer host's message, a broken line): ignored.</summary>
    public sealed class UnknownMessage : HostMessage
    {
        public UnknownMessage(string line) => Line = line;

        public string Line { get; }
    }
}
