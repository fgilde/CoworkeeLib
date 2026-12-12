using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Coworkee.Ide;

/// <summary>
/// A permission of the app: its name, the group and display name of its definition, the permission it needs, the demo roles that have it.
/// Library permissions the roles use have no definition here (Group null) and keep the constant they are written as, e.g. ReportPermissions.View.
/// </summary>
public sealed record PermissionRow(string Name, string? Group, string? DisplayName, string? Parent, IReadOnlyList<string> Roles);

/// <summary>The app's permissions read from its code with the Roslyn syntax tree only (nothing is built or loaded).</summary>
public static class PermissionScan
{
    public static IReadOnlyList<PermissionRow> Read(string root, string app)
    {
        var src = Path.Combine(root, "src");
        if (!Directory.Exists(src))
        {
            return [];
        }

        var constants = Constants(Path.Combine(src, $"{app}.Contracts"));
        var resolve = (ExpressionSyntax e) => Resolve(e, constants);
        var definitions = Definitions(src, resolve);
        var roles = Roles(Path.Combine(src, $"{app}.Migrations"), resolve);

        var names = constants.Where(c => !c.Key.EndsWith(".GroupName", StringComparison.Ordinal)).Select(c => c.Value)
            .Concat(definitions.Keys).Concat(roles.SelectMany(r => r.Value))
            .Except(definitions.Values.Select(d => d.Group).OfType<string>())
            .Distinct(StringComparer.Ordinal);
        return [.. names.Select(n => definitions.TryGetValue(n, out var d)
                ? new PermissionRow(n, d.Group, d.DisplayName, d.Parent, RolesOf(n))
                : new PermissionRow(n, null, null, null, RolesOf(n)))
            .OrderBy(r => r.Group is null)
            .ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase)];

        IReadOnlyList<string> RolesOf(string name) => [.. roles.Where(r => r.Value.Contains(name)).Select(r => r.Key).Order(StringComparer.OrdinalIgnoreCase)];
    }

    // public const string X = "..." in the (nested) static classes of the Permissions files: SalesPermissions.Orders.View -> Sales.Orders.View
    private static Dictionary<string, string> Constants(string contracts)
    {
        var constants = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var root in Trees(contracts, f => Path.GetFileName(f).Contains("Permissions", StringComparison.Ordinal)))
        {
            foreach (var field in root.DescendantNodes().OfType<FieldDeclarationSyntax>().Where(f => f.Modifiers.Any(SyntaxKind.ConstKeyword)))
            {
                var classes = string.Join('.', field.Ancestors().OfType<TypeDeclarationSyntax>().Reverse().Select(t => t.Identifier.Text));
                foreach (var variable in field.Declaration.Variables)
                {
                    if (variable.Initializer?.Value is LiteralExpressionSyntax { Token.Value: string value })
                    {
                        constants[$"{classes}.{variable.Identifier.Text}"] = value;
                    }
                }
            }
        }

        return constants;
    }

    // .Group(name, "Display") and .Add(name, "Display"[, parent]) in the classes that implement IPermissionDefinitionContributor
    private static Dictionary<string, (string? Group, string? DisplayName, string? Parent)> Definitions(string src, Func<ExpressionSyntax, string> resolve)
    {
        var definitions = new Dictionary<string, (string? Group, string? DisplayName, string? Parent)>(StringComparer.Ordinal);
        foreach (var root in Trees(src, _ => true))
        {
            foreach (var type in root.DescendantNodes().OfType<ClassDeclarationSyntax>()
                .Where(c => c.BaseList?.Types.Any(t => t.Type.ToString().EndsWith("IPermissionDefinitionContributor", StringComparison.Ordinal)) == true))
            {
                foreach (var add in type.DescendantNodes().OfType<InvocationExpressionSyntax>().Where(i => Method(i) == "Add" && i.ArgumentList.Arguments.Count >= 2))
                {
                    var arguments = add.ArgumentList.Arguments;
                    var group = Receivers(add).FirstOrDefault(r => Method(r) == "Group" && r.ArgumentList.Arguments.Count > 0);
                    definitions[resolve(arguments[0].Expression)] = (
                        group is null ? null : resolve(group.ArgumentList.Arguments[0].Expression),
                        Text(arguments[1].Expression),
                        arguments.Count > 2 ? resolve(arguments[2].Expression) : null);
                }
            }
        }

        return definitions;
    }

    // new SeedRole("Name", ..., [...]) in DemoSeed.cs and new("Name", ..., [...]) in the Roles of DemoUsers.cs
    private static Dictionary<string, HashSet<string>> Roles(string migrations, Func<ExpressionSyntax, string> resolve)
    {
        var roles = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        if (Tree(Path.Combine(migrations, "DemoSeed.cs")) is { } seed)
        {
            foreach (var creation in seed.DescendantNodes().OfType<BaseObjectCreationExpressionSyntax>()
                .Where(c => c is ObjectCreationExpressionSyntax { Type: var t } && t.ToString().EndsWith("SeedRole", StringComparison.Ordinal) && c.ArgumentList?.Arguments.Count >= 3))
            {
                if (Text(creation.ArgumentList!.Arguments[0].Expression) is { } name)
                {
                    Of(name).UnionWith(Names(creation.ArgumentList.Arguments[2].Expression, seed, resolve));
                }
            }
        }

        if (Tree(Path.Combine(migrations, "DemoUsers.cs")) is { } users)
        {
            var list = users.DescendantNodes().OfType<VariableDeclaratorSyntax>().FirstOrDefault(v => v.Identifier.Text == "Roles")?.Initializer?.Value;
            foreach (var creation in list?.DescendantNodes().OfType<BaseObjectCreationExpressionSyntax>() ?? [])
            {
                if (creation.ArgumentList?.Arguments is { Count: >= 3 } arguments && Text(arguments[0].Expression) is { } name)
                {
                    Of(name).UnionWith(Names(arguments[2].Expression, users, resolve));
                }
            }
        }

        return roles;

        HashSet<string> Of(string role) => roles.TryGetValue(role, out var set) ? set : roles[role] = new HashSet<string>(StringComparer.Ordinal);
    }

    // [a, b, .. Shared] or Shared: the elements, local arrays and properties of the file resolved
    private static IEnumerable<string> Names(ExpressionSyntax expression, SyntaxNode file, Func<ExpressionSyntax, string> resolve, int depth = 0)
    {
        if (depth > 5)
        {
            yield break;
        }

        IEnumerable<ExpressionSyntax> elements = expression switch
        {
            CollectionExpressionSyntax collection => collection.Elements.Select(e => e switch
            {
                ExpressionElementSyntax item => item.Expression,
                SpreadElementSyntax spread => spread.Expression,
                _ => null,
            }).OfType<ExpressionSyntax>(),
            InitializerExpressionSyntax initializer => initializer.Expressions,
            ArrayCreationExpressionSyntax { Initializer: { } initializer } => initializer.Expressions,
            ImplicitArrayCreationExpressionSyntax creation => creation.Initializer.Expressions,
            _ => [expression],
        };

        foreach (var element in elements)
        {
            if (!ReferenceEquals(element, expression))
            {
                foreach (var name in Names(element, file, resolve, depth + 1))
                {
                    yield return name;
                }
            }
            else if (element is IdentifierNameSyntax identifier && Member(file, identifier.Identifier.Text) is { } value)
            {
                foreach (var name in Names(value, file, resolve, depth + 1))
                {
                    yield return name;
                }
            }
            else if (element is LiteralExpressionSyntax or MemberAccessExpressionSyntax)
            {
                yield return resolve(element);
            }
        }
    }

    // the value of a field, property or local named so in the file: Shared => [...]
    private static ExpressionSyntax? Member(SyntaxNode file, string name) =>
        file.DescendantNodes().OfType<VariableDeclaratorSyntax>().FirstOrDefault(v => v.Identifier.Text == name)?.Initializer?.Value
        ?? file.DescendantNodes().OfType<PropertyDeclarationSyntax>().Where(p => p.Identifier.Text == name)
            .Select(p => p.ExpressionBody?.Expression ?? p.Initializer?.Value).FirstOrDefault();

    private static string Resolve(ExpressionSyntax expression, Dictionary<string, string> constants)
    {
        if (Text(expression) is { } text)
        {
            return text;
        }

        var written = string.Concat(expression.ToString().Where(c => !char.IsWhiteSpace(c)));
        if (written.StartsWith("global::", StringComparison.Ordinal))
        {
            written = written["global::".Length..];
        }

        return constants.TryGetValue(written, out var value)
            ? value
            : constants.FirstOrDefault(c => written.EndsWith("." + c.Key, StringComparison.Ordinal) || c.Key.EndsWith("." + written, StringComparison.Ordinal)).Value ?? written;
    }

    private static string? Text(ExpressionSyntax expression) => expression is LiteralExpressionSyntax { Token.Value: string text } ? text : null;

    private static string? Method(InvocationExpressionSyntax invocation) => invocation.Expression switch
    {
        MemberAccessExpressionSyntax member => member.Name.Identifier.Text,
        IdentifierNameSyntax identifier => identifier.Identifier.Text,
        _ => null,
    };

    // context.Group(...).Add(a).Add(b): the invocations the call is made on, innermost last
    private static IEnumerable<InvocationExpressionSyntax> Receivers(InvocationExpressionSyntax invocation)
    {
        var current = (invocation.Expression as MemberAccessExpressionSyntax)?.Expression;
        while (current is InvocationExpressionSyntax receiver)
        {
            yield return receiver;
            current = (receiver.Expression as MemberAccessExpressionSyntax)?.Expression;
        }
    }

    private static IEnumerable<SyntaxNode> Trees(string folder, Func<string, bool> include) => Directory.Exists(folder)
        ? Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(include)
            .Select(Tree).OfType<SyntaxNode>()
        : [];

    private static SyntaxNode? Tree(string path) => File.Exists(path) ? CSharpSyntaxTree.ParseText(File.ReadAllText(path), path: path).GetRoot() : null;
}
