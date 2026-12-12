using System;
using System.ComponentModel;
using System.Diagnostics;

namespace Coworkee.VisualStudio.Core
{
    /// <summary>
    /// Ends a process with its children: .NET Framework's <see cref="Process.Kill()"/> ends only the process itself and would leave
    /// <c>coworkee run</c> and the app host of a killed host running.
    /// </summary>
    public static class ProcessTree
    {
        /// <summary>Waits up to <paramref name="milliseconds"/> for the process to end by itself, then kills it with its children.</summary>
        public static void EndOrKill(Process process, int milliseconds)
        {
            try
            {
                if (process.WaitForExit(milliseconds))
                {
                    return;
                }

                using (var taskkill = Process.Start(new ProcessStartInfo("taskkill", $"/T /F /PID {process.Id}") { UseShellExecute = false, CreateNoWindow = true }))
                {
                    taskkill?.WaitForExit(10000);
                }

                if (!process.HasExited)
                {
                    process.Kill();
                }
            }
            catch (Exception exception) when (exception is InvalidOperationException || exception is Win32Exception)
            {
                // ended meanwhile
            }
        }
    }
}
