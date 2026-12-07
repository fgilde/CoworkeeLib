using System.CommandLine;

namespace Coworkee.Cli.Commands;

internal static class MigrationsCommand
{
    private static readonly Argument<string> Name = Names.Simple("name", "Name of the migration, for example AddOrders.");

    public static Command Create()
    {
        var add = new Command("add", "Add an EF Core migration to the infrastructure project.") { Name }
            .Handle(async (result, cancellationToken) =>
            {
                var solution = Solution.Find(Environment.CurrentDirectory);
                // dotnet ef reads the project's metadata before it builds: without a restore (a fresh clone or worktree) it fails with NETSDK1004
                if (NeedsRestore(solution) && await Shell.RunAsync(["dotnet", "restore"], solution.Root, cancellationToken) is var restored and not 0)
                {
                    return restored;
                }

                return await Shell.RunAsync(AddArgs(solution, result.GetValue(Name)!), cancellationToken: cancellationToken);
            });
        return new Command("migrations", "Manage database migrations.") { add };
    }

    public static bool NeedsRestore(Solution solution) =>
        !File.Exists(Path.Combine(Path.GetDirectoryName(solution.Project("Infrastructure"))!, "obj", "project.assets.json"));

    public static string[] AddArgs(Solution solution, string name)
    {
        var infrastructure = solution.Project("Infrastructure");
        return ["dotnet", "ef", "migrations", "add", name, "--project", infrastructure, "--startup-project", infrastructure];
    }
}
