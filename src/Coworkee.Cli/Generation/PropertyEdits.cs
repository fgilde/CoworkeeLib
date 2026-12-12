using System.Text.RegularExpressions;
using Coworkee.Cli.Commands;
using Coworkee.Cli.Spec;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Coworkee.Cli.Generation;

/// <summary>
/// Adds, changes and removes one property of a generated entity in every file the generator wrote for it, with the generator's own text
/// (<see cref="ServerFiles"/>, <see cref="CommandFiles"/>, <see cref="ClientFiles"/>). A place that is not in the generated shape is listed as not changed.
/// </summary>
internal static class PropertyEdits
{
    public static async Task<EditPlan> AddAsync(Solution solution, ExistingEntity entity, PropertySpec property, IReadOnlyList<EnumSpec> enums, CancellationToken cancellationToken)
    {
        if (entity.Property(property.Name) is not null || entity.Properties.Any(p => EntityModel.Field(p) == EntityModel.Field(property)))
        {
            throw new CliException($"{entity.Name} has a property {property.Name} already; change it with coworkee entity property change.");
        }

        return await EditAsync(solution, entity, null, property, [.. entity.Properties, property], enums, cancellationToken);
    }

    public static async Task<EditPlan> ChangeAsync(Solution solution, ExistingEntity entity, PropertySpec property, IReadOnlyList<EnumSpec> enums, CancellationToken cancellationToken)
    {
        var old = entity.Property(property.Name) ?? throw Unknown(entity, property.Name);
        return await EditAsync(solution, entity, old, property, [.. entity.Properties.Select(p => p == old ? property : p)], enums, cancellationToken);
    }

    public static EditPlan Remove(Solution solution, ExistingEntity entity, string name)
    {
        var old = entity.Property(name) ?? throw Unknown(entity, name);
        return EditAsync(solution, entity, old, null, [.. entity.Properties.Where(p => p != old)], [], CancellationToken.None).GetAwaiter().GetResult();
    }

    private static CliException Unknown(ExistingEntity entity, string name) =>
        new($"{entity.Name} has no property {name}; its properties: {string.Join(", ", entity.Properties.Select(p => p.Name))}.");

    private static async Task<EditPlan> EditAsync(Solution solution, ExistingEntity entity, PropertySpec? old, PropertySpec? @new, IReadOnlyList<PropertySpec> properties, IReadOnlyList<EnumSpec> enums, CancellationToken cancellationToken)
    {
        // the enums the entity uses already come with their values: defaults are checked against them
        var used = properties.Where(p => p.Type == PropertyType.Enum && enums.All(e => e.Name != p.Enum)).Select(p => p.Enum!).Distinct();
        var spec = new AppSpec
        {
            Name = solution.Name,
            Options = { ["samples"] = solution.HasSamples },
            Modules = [new ModuleSpec { Name = entity.Module, Entities = [entity.Spec(properties)] }],
            Enums = [.. enums, .. used.Select(name => ExistingModel.Enum(solution, name)).OfType<EnumSpec>()],
        };
        var index = ExistingModel.Index(solution, spec);
        if (@new is not null)
        {
            FeatureOptions.Validate(spec, index);
        }

        var (before, after) = (entity.Model(index), entity.Model(index, properties));
        var plan = new EditPlan(solution);
        var files = entity.Files;
        var key = (old ?? @new)!;
        foreach (var site in Sites(entity))
        {
            var oldText = old is null ? null : site.Snippet(before, old, plan.Text(site.Path));
            var newText = @new is null ? null : site.Snippet(after, @new, plan.Text(site.Path));
            if (oldText is not null || newText is not null)
            {
                var edit = SourceSites.Apply(site.Path, site.Name, plan.Text(site.Path), text => site.Locate(text, key), newText, expected: oldText is not null);
                if (site.Name == "property" && edit.Text is null)
                {
                    throw new CliException($"{files.Domain}: property {key.Name}: {edit.Reason}; nothing changed.");
                }

                plan.Add(edit);
            }
        }

        if (!entity.CodeGen && (old?.Type == PropertyType.Reference || @new?.Type == PropertyType.Reference))
        {
            plan.Add(ReferenceRecord(files, plan.Text(files.Dto), key, old is { Type: PropertyType.Reference } ? ServerFiles.ReferenceRecord(before, old) : null,
                @new is { Type: PropertyType.Reference } ? ServerFiles.ReferenceRecord(after, @new) : null));
        }

        if (old?.Type == PropertyType.Reference || @new?.Type == PropertyType.Reference)
        {
            plan.Add(Expand(files, plan.Text(files.Page), key.Name, old?.Type == PropertyType.Reference, @new?.Type == PropertyType.Reference));
        }

        Validator(plan, entity, old, @new, before, after);
        GlobalSearch(plan, entity, old, @new, after);
        if (before.Describe != after.Describe)
        {
            Describe(plan, solution, entity, before.Describe, after.Describe);
        }
        if (@new is not null)
        {
            await AddDependenciesAsync(solution, plan, entity, @new, after, enums, cancellationToken);
        }

        return plan;
    }

    // usings, the project reference of a reference into another module and new enums
    private static async Task AddDependenciesAsync(Solution solution, EditPlan plan, ExistingEntity entity, PropertySpec property, EntityModel model, IReadOnlyList<EnumSpec> enums, CancellationToken cancellationToken)
    {
        var files = entity.Files;
        if (property.Type == PropertyType.Enum)
        {
            plan.Add(SourceSites.Using(files.Domain, plan.Text(files.Domain), $"{solution.Name}.Contracts", before: $"{solution.Name}.Contracts.{entity.Module}"));
        }

        foreach (var file in FeatureWriter.EnumFiles(solution, [.. enums.Where(e => e.Name == property.Enum)]).Where(f => !plan.Exists(f.Path)))
        {
            plan.Create(file.Path, file.Content);
        }

        if (property.Type != PropertyType.Reference || model.Target(property).Module is var module && module == entity.Module)
        {
            return;
        }

        plan.Add(SourceSites.Using(files.Domain, plan.Text(files.Domain), $"{solution.Name}.{module}.Domain"));
        plan.Add(SourceSites.Using(files.AddEdit, plan.Text(files.AddEdit), $"{solution.Name}.{module}.Domain"));
        var target = Path.Combine(solution.Src, $"{solution.Name}.{module}", $"{solution.Name}.{module}.csproj");
        if (File.Exists(target) && File.ReadAllText(target).Contains($"{solution.Name}.{entity.Module}.csproj", StringComparison.OrdinalIgnoreCase))
        {
            throw new CliException($"{module} references {entity.Module} already; {entity.Module} cannot reference {module} back.");
        }

        await plan.EditAsync($"src/{solution.Name}.{entity.Module}/{solution.Name}.{entity.Module}.csproj", text => AppEdits.AddToItems(text, ServerFiles.ModuleReference(solution.Name, module)), "project reference", cancellationToken);
    }

    /// <summary>One place of a property: the file, how to find the property's text in it, and the generator's text for a property (null: none there).</summary>
    private sealed record Site(string Name, string Path, Func<string, PropertySpec, Spot> Locate, Func<EntityModel, PropertySpec, string?, string?> Snippet);

    private static IEnumerable<Site> Sites(ExistingEntity entity)
    {
        var (files, name) = (entity.Files, entity.Name);
        yield return new("property", files.Domain, (text, p) => Domain(text, name, p), (e, p, _) => ServerFiles.DomainMember(e, p));
        if (!entity.CodeGen)
        {
            yield return new("DTO parameter", files.Dto, (text, p) => DtoParameters(text, name + "Dto", p),
                (e, p, _) => ServerFiles.DtoMember(e, p)[2..]);
        }

        yield return new("request property", files.Request, (text, p) => RequestMembers(text, $"AddEdit{name}Request", p), (_, p, _) => $"    {EntityModel.Settable(p)}\n");
        yield return new("table mapping", files.ModelContributor, (text, p) => Contributor(text, entity, p),
            (_, p, _) => ServerFiles.Configuration(p).ToList() is { Count: > 0 } lines ? string.Concat(lines.Select(l => $"        {l}\n")) : null);
        yield return new("reference lookup", files.AddEdit, (text, p) => Handler(text, name, s => IsLookup(s, p), before: IsEntityDeclaration, emptyLineAfter: true),
            (e, p, _) => p.Type == PropertyType.Reference ? CommandFiles.Lookup(e, p) : null);
        yield return new("handler assignment", files.AddEdit, (text, p) => Handler(text, name, s => AssignedMember(s) is { } member && Names(p).Contains(member), before: IsReturn, after: s => AssignedMember(s) is not null),
            (_, p, _) => CommandFiles.Assignment(p));
        yield return new("unique check", files.AddEdit, (text, p) => Handler(text, name, s => s is IfStatementSyntax check && Names(p).Any(n => check.Condition.ToString().Contains($"e.{n} == entity.{n}", StringComparison.Ordinal)), before: IsReturn, emptyLineAfter: true),
            (e, p, _) => p.Unique ? CommandFiles.UniqueCheck(e, p) : null);
        if (!entity.CodeGen && entity.Mapping == MappingStrategy.Manual)
        {
            yield return new("mapping argument", files.Mapping, (text, p) => MappingArguments(text, name, p), (e, p, _) => CommandFiles.Mapped(e, p));
        }

        yield return new("page column", files.Page, (text, p) => Columns(text, entity, p), (e, p, _) => p.Type != PropertyType.Text ? ClientFiles.Column(e, p) : null);
        yield return new("search field", files.PageCode, (text, p) => SearchFields(text, entity, p), (e, p, _) => (p.Searchable ?? EntityModel.IsText(p)) ? ClientFiles.SearchField(e, p) : null);
        yield return new("edit initializer", files.PageCode, (text, p) => EditInitializer(text, entity, p), (_, p, _) => ClientFiles.EditField(p));
        yield return new("edit form field", files.PageCode, (text, p) => Configure(text, entity, p), (e, p, text) => ClientFiles.ConfigureLine(e, p, Order(text, p)));
    }

    private static string[] Names(PropertySpec p) => [p.Name, p.Name + "Id"];

    private static Spot Domain(string text, string name, PropertySpec p)
    {
        var (type, reason) = SourceSites.Type(SourceSites.Parse(text), name);
        if (type is null)
        {
            return Spot.Fail(reason!);
        }

        var properties = type.Members.OfType<PropertyDeclarationSyntax>().ToList();
        if (SourceSites.Repeated(properties.Select(m => m.Identifier.Text)) is { } times)
        {
            return Spot.Fail(SourceSites.Times(times));
        }

        var anchor = properties.FirstOrDefault(m => m.Identifier.Text == "TenantId" || m.Type.ToString().StartsWith("List<", StringComparison.Ordinal));
        return anchor is null ? Spot.Fail(SourceSites.NotFound)
            : new Lines([.. properties.Where(m => Names(p).Contains(m.Identifier.Text)).Select(m => SourceSites.Range(text, m, emptyLineAfter: true))], SourceSites.LineStart(text, anchor.SpanStart));
    }

    private static Spot DtoParameters(string text, string type, PropertySpec p)
    {
        var (declaration, reason) = SourceSites.Type(SourceSites.Parse(text), type);
        return declaration is null ? Spot.Fail(reason!)
            : declaration.ParameterList is not { } list ? Spot.Fail(SourceSites.NotFound)
            : SourceSites.List(list.Parameters, m => Names(p).Contains(m.Identifier.Text), list.OpenParenToken.Span.End);
    }

    private static Spot RequestMembers(string text, string type, PropertySpec p)
    {
        var (declaration, reason) = SourceSites.Type(SourceSites.Parse(text), type);
        if (declaration is null)
        {
            return Spot.Fail(reason!);
        }

        var members = declaration.Members.OfType<PropertyDeclarationSyntax>().ToList();
        return SourceSites.Repeated(members.Select(m => m.Identifier.Text)) is { } times ? Spot.Fail(SourceSites.Times(times))
            : members.Count == 0 ? new Lines([], SourceSites.LineStart(text, declaration.CloseBraceToken.SpanStart))
            : new Lines([.. members.Where(m => Names(p).Contains(m.Identifier.Text)).Select(m => SourceSites.Range(text, m))], SourceSites.LineAfter(text, members[^1].Span.End), Between: true);
    }

    // a property's lines go after those of the properties before it, so a change keeps the order the generator writes
    private static Spot Contributor(string text, ExistingEntity entity, PropertySpec p)
    {
        var (lambda, reason) = SourceSites.One(SourceSites.Parse(text).DescendantNodes().OfType<LambdaExpressionSyntax>()
            .Where(l => l.Block is not null && l.Parent?.Parent?.Parent is InvocationExpressionSyntax call && call.Expression.ToString() == $"modelBuilder.Entity<{entity.Name}>"));
        static Regex Mentions(string property) => new($@"\be\.{Regex.Escape(property)}(Id)?(\)| \}})");
        var (own, earlier) = (Mentions(p.Name), entity.Properties.TakeWhile(q => q.Name != p.Name).Select(q => Mentions(q.Name)).ToList());
        return lambda is null ? Spot.Fail(reason!)
            : SourceSites.Statements(text, lambda.Block, s => own.IsMatch(s.ToString()),
                after: s => s.ToString().StartsWith("entity.ToTable(", StringComparison.Ordinal) || earlier.Any(e => e.IsMatch(s.ToString())));
    }

    private static Spot Handler(string text, string name, Func<StatementSyntax, bool> match, Func<StatementSyntax, bool> before, bool emptyLineAfter = false, Func<StatementSyntax, bool>? after = null)
    {
        var (method, reason) = SourceSites.Method(SourceSites.Parse(text), $"AddEdit{name}Handler", "HandleAsync");
        return method is null ? Spot.Fail(reason!) : SourceSites.Statements(text, method.Body, match, before, emptyLineAfter, after);
    }

    private static bool IsLookup(StatementSyntax statement, PropertySpec p) => statement switch
    {
        LocalDeclarationStatementSyntax local => local.Declaration.Variables.Any(v => v.Identifier.Text == "referenced" + p.Name),
        IfStatementSyntax check => Regex.IsMatch(check.Condition.ToString(), $@"\breferenced{Regex.Escape(p.Name)} is null\b"),
        _ => false,
    };

    private static bool IsEntityDeclaration(StatementSyntax statement) =>
        statement is LocalDeclarationStatementSyntax local && local.Declaration.Variables.Any(v => v.Identifier.Text == "entity");

    private static bool IsReturn(StatementSyntax statement) => statement is ReturnStatementSyntax { Expression: { } value } && value.ToString() == "entity.ToDto()";

    private static string? AssignedMember(StatementSyntax statement) =>
        statement is ExpressionStatementSyntax { Expression: AssignmentExpressionSyntax { Left: MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.Text: "entity" } } member } }
            ? member.Name.Identifier.Text : null;

    private static Spot MappingArguments(string text, string name, PropertySpec p)
    {
        var (method, reason) = SourceSites.Method(SourceSites.Parse(text), name + "Mapping", "ToDto");
        if (method is null)
        {
            return Spot.Fail(reason!);
        }

        if (method.ExpressionBody?.Expression is not BaseObjectCreationExpressionSyntax { ArgumentList: { } arguments })
        {
            return Spot.Fail(SourceSites.NotFound);
        }

        return SourceSites.List(arguments.Arguments, a => a.ToString() == $"entity.{p.Name}" || a.ToString() == $"entity.{p.Name}Id"
            || a.ToString().StartsWith($"entity.{p.Name} is null ? null : ", StringComparison.Ordinal), arguments.OpenParenToken.Span.End);
    }

    private static IReadOnlyList<string> Earlier(ExistingEntity entity, PropertySpec p) => [.. entity.Properties.TakeWhile(q => q.Name != p.Name).Select(q => q.Name)];

    private static Spot SearchFields(string text, ExistingEntity entity, PropertySpec p)
    {
        var (name, earlier) = (entity.Name, Earlier(entity, p));
        var (field, reason) = SourceSites.One(SourceSites.Parse(text).DescendantNodes().OfType<VariableDeclaratorSyntax>().Where(v => v.Identifier.Text == "SearchFields"));
        return field is null ? Spot.Fail(reason!)
            : field.Initializer?.Value is not CollectionExpressionSyntax list ? Spot.Fail(SourceSites.NotFound)
            : SourceSites.List(list.Elements, e => e.ToString() == $"nameof({name}Dto.{p.Name})", list.OpenBracketToken.Span.End,
                after: e => earlier.Any(q => e.ToString() == $"nameof({name}Dto.{q})"));
    }

    private static Spot EditInitializer(string text, ExistingEntity entity, PropertySpec p)
    {
        var (method, reason) = SourceSites.Method(SourceSites.Parse(text), entity.Files.Plural + "Page", "EditAsync", entity.Name + "Dto");
        if (method is null)
        {
            return Spot.Fail(reason!);
        }

        var (creation, missing) = SourceSites.One(method.DescendantNodes().OfType<ObjectCreationExpressionSyntax>().Where(c => c.Type.ToString() == $"AddEdit{entity.Name}Request" && c.Initializer is not null));
        return creation is null ? Spot.Fail(missing!)
            : SourceSites.List(creation.Initializer!.Expressions, e => e is AssignmentExpressionSyntax { Left: IdentifierNameSyntax left } && Names(p).Contains(left.Identifier.Text), creation.Initializer.OpenBraceToken.Span.End + 1);
    }

    private static Spot Configure(string text, ExistingEntity entity, PropertySpec p)
    {
        var (method, reason) = SourceSites.Method(SourceSites.Parse(text), entity.Files.Plural + "Page", "Configure");
        var field = new Regex($@"^meta\.Property\(p => p\.{Regex.Escape(p.Name)}(Id)?\)");
        return method is null ? Spot.Fail(reason!) : SourceSites.Statements(text, method.Body, s => field.IsMatch(s.ToString()));
    }

    // the form keeps the position of a changed field; a new one goes last
    private static int Order(string? text, PropertySpec p)
    {
        var orders = Regex.Matches(text ?? string.Empty, @"meta\.Property\(p => p\.(\w+)\)[^;]*?\.WithOrder\((\d+)\)").ToList();
        return orders.FirstOrDefault(m => Names(p).Contains(m.Groups[1].Value)) is { } own ? int.Parse(own.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture)
            : orders.Count == 0 ? 0 : orders.Max(m => int.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture)) + 1;
    }

    // the columns of the table: one element per column, between <Columns> and </Columns>; a workflow column stays last
    private static Spot Columns(string text, ExistingEntity entity, PropertySpec p)
    {
        var lines = text.Split('\n');
        var (open, close) = (Array.FindAll(lines, l => l.Trim() == "<Columns>").Length, Array.FindAll(lines, l => l.Trim() == "</Columns>").Length);
        if (open != 1 || close != 1)
        {
            return Spot.Fail(open == 0 || close == 0 ? SourceSites.NotFound : SourceSites.Times(Math.Max(open, close)));
        }

        var (first, last) = (Array.FindIndex(lines, l => l.Trim() == "<Columns>") + 1, Array.FindIndex(lines, l => l.Trim() == "</Columns>"));
        var columns = new List<(int Start, int End, string Text)>();
        for (var i = first; i < last; i++)
        {
            var start = i;
            var indent = lines[i].Length - lines[i].TrimStart().Length;
            if (!lines[i].TrimEnd().EndsWith("/>", StringComparison.Ordinal))
            {
                while (i < last && !(lines[i].Length - lines[i].TrimStart().Length == indent && lines[i].TrimStart().StartsWith("</", StringComparison.Ordinal)))
                {
                    i++;
                }
            }

            columns.Add((Offset(lines, start), Offset(lines, Math.Min(i, last - 1) + 1), string.Join('\n', lines[start..(Math.Min(i, last - 1) + 1)])));
        }

        if (SourceSites.Repeated(columns.Select(c => c.Text)) is { } times)
        {
            return Spot.Fail(SourceSites.Times(times));
        }

        // after the column of the last property before it; the first property's column goes first
        bool Shows((int Start, int End, string Text) column, string name) =>
            column.Text.Contains($"Property=\"e => e.{name}\"", StringComparison.Ordinal) || column.Text.Contains($"Property=\"e => e.{name}!.", StringComparison.Ordinal);
        var earlier = entity.Properties.TakeWhile(q => q.Name != p.Name).Select(q => q.Name).ToList();
        var previous = columns.FindLastIndex(c => earlier.Any(name => Shows(c, name)));
        var insert = previous >= 0 ? columns[previous].End : columns.FirstOrDefault(c => entity.Properties.Any(q => Shows(c, q.Name)) || c.Text.TrimStart().StartsWith("<CoworkeeWorkflowColumn", StringComparison.Ordinal)) is { Text: not null } next ? next.Start : Offset(lines, last);
        return new Lines([.. columns.Where(c => Shows(c, p.Name)).Select(c => (c.Start, c.End))], insert);
    }

    private static int Offset(string[] lines, int line) => lines.Take(line).Sum(l => l.Length + 1);

    // the reference records in the body of the DTO; the last one gone, the body is ';' again as the generator writes it
    private static SiteEdit ReferenceRecord(EntityFiles files, string? text, PropertySpec p, string? oldRecord, string? newRecord)
    {
        const string Site = "DTO reference record";
        if (text is null)
        {
            return SiteEdit.NotChanged(files.Dto, Site, SourceSites.Missing);
        }

        var (dto, reason) = SourceSites.Type(SourceSites.Parse(text), files.Name + "Dto");
        if (dto is null)
        {
            return SiteEdit.NotChanged(files.Dto, Site, reason!);
        }

        if (dto.OpenBraceToken.IsKind(SyntaxKind.None))
        {
            return oldRecord is not null ? SiteEdit.NotChanged(files.Dto, Site, SourceSites.NotFound)
                : SiteEdit.Changed(files.Dto, Site, text[..dto.SemicolonToken.SpanStart] + "\n{\n" + newRecord!.ReplaceLineEndings("\n") + "}" + text[dto.SemicolonToken.Span.End..]);
        }

        var edit = SourceSites.Apply(files.Dto, Site, text, current =>
        {
            var record = (TypeDeclarationSyntax)SourceSites.Type(SourceSites.Parse(current), files.Name + "Dto").Type!;
            var members = record.Members.OfType<RecordDeclarationSyntax>().ToList();
            return members.Count == 0 ? new Lines([], SourceSites.LineStart(current, record.CloseBraceToken.SpanStart))
                : new Lines([.. members.Where(m => m.Identifier.Text == p.Name + "Reference").Select(m => SourceSites.Range(current, m))], SourceSites.LineAfter(current, members[^1].Span.End), Between: true);
        }, newRecord, oldRecord is not null);
        if (edit.Text is { } changed && SourceSites.Type(SourceSites.Parse(changed), files.Name + "Dto").Type is { Members.Count: 0 } empty)
        {
            return SiteEdit.Changed(files.Dto, Site, changed[..empty.ParameterList!.Span.End] + ";" + changed[empty.CloseBraceToken.Span.End..]);
        }

        return edit;
    }

    // Expand="A,B" of the table: the list loads the references it shows
    private static SiteEdit Expand(EntityFiles files, string? text, string name, bool had, bool has)
    {
        const string Site = "page expand";
        if (text is null)
        {
            return SiteEdit.NotChanged(files.Page, Site, SourceSites.Missing);
        }

        var tables = Regex.Matches(text, @"<CoworkeeDataTable\b[^>]*>").ToList();
        if (tables.Count != 1)
        {
            return SiteEdit.NotChanged(files.Page, Site, tables.Count == 0 ? SourceSites.NotFound : SourceSites.Times(tables.Count));
        }

        var expand = Regex.Match(tables[0].Value, @" Expand=""([^""]*)""");
        var names = expand.Success ? expand.Groups[1].Value.Split(',', StringSplitOptions.RemoveEmptyEntries).ToList() : [];
        if (had && !names.Contains(name))
        {
            return SiteEdit.NotChanged(files.Page, Site, SourceSites.NotFound);
        }

        if (!has)
        {
            names.Remove(name);
        }
        else if (!names.Contains(name))
        {
            names.Add(name);
        }

        var attribute = names.Count == 0 ? string.Empty : $" Expand=\"{string.Join(",", names)}\"";
        var tag = expand.Success ? tables[0].Value.Replace(expand.Value, attribute, StringComparison.Ordinal)
            : tables[0].Value.Replace($"EntitySet=\"{files.Plural}\"", $"EntitySet=\"{files.Plural}\"{attribute}", StringComparison.Ordinal);
        return tag == tables[0].Value && has && !had && !expand.Success ? SiteEdit.NotChanged(files.Page, Site, SourceSites.NotFound)
            : SiteEdit.Changed(files.Page, Site, text[..tables[0].Index] + tag + text[(tables[0].Index + tables[0].Length)..]);
    }

    // the text that names a row (delete prompts, workflow inbox) follows the display property; references from other entities show it too
    private static void Describe(EditPlan plan, Solution solution, ExistingEntity entity, string before, string after)
    {
        var files = entity.Files;
        var (page, describe) = (plan.Text(files.Page), $"DescribeItem=\"e => {before}\"");
        plan.Add(page is null ? SiteEdit.NotChanged(files.Page, "page describe", SourceSites.Missing)
            : Regex.Matches(page, Regex.Escape(describe)).Count is var count && count != 1 ? SiteEdit.NotChanged(files.Page, "page describe", count == 0 ? SourceSites.NotFound : SourceSites.Times(count))
            : SiteEdit.Changed(files.Page, "page describe", page.Replace(describe, $"DescribeItem=\"e => {after}\"", StringComparison.Ordinal)));
        if (plan.Text(files.Workflow) is { } workflow && workflow.Contains($".Describe(e => {before})", StringComparison.Ordinal))
        {
            plan.Add(SiteEdit.Changed(files.Workflow, "workflow describe", workflow.Replace($".Describe(e => {before})", $".Describe(e => {after})", StringComparison.Ordinal)));
        }

        var navigation = new Regex($@"public {Regex.Escape(entity.Name)}\? \w+ \{{ get; set; \}}");
        foreach (var other in ExistingModel.Entities(solution).Where(e => e.Name != entity.Name || e.Module != entity.Module))
        {
            var domain = new EntityFiles(solution.Name, other.Module, other.Name, other.Plural).Domain;
            if (plan.Text(domain) is { } text && navigation.IsMatch(text))
            {
                plan.Add(SiteEdit.NotChanged(domain, "reference display", $"{other.Name} shows {entity.Name} by its display text; check its DTO, mapping and page"));
            }
        }
    }

    // the validator file appears with its first rule and goes with its last; a url brings BeAWebAddress
    private static void Validator(EditPlan plan, ExistingEntity entity, PropertySpec? old, PropertySpec? @new, EntityModel before, EntityModel after)
    {
        const string Site = "validator rule";
        static string? Rule(PropertySpec? p) => p is not null && CommandFiles.Rule(p) is { Length: > 0 } rule ? $"        RuleFor(c => c.Request.{EntityModel.Field(p)}){rule};\n" : null;
        var (path, oldRule, newRule) = (entity.Files.Validator, Rule(old), Rule(@new));
        if (oldRule is null && newRule is null)
        {
            return;
        }

        var text = plan.Text(path);
        if (text is null)
        {
            if (oldRule is not null)
            {
                plan.Add(SiteEdit.NotChanged(path, Site, SourceSites.Missing));
            }
            else
            {
                plan.Create(path, CommandFiles.Validator(entity.Model(SpecIndex.Empty, [@new!]))!);
            }

            return;
        }

        var key = (old ?? @new)!;
        var field = new Regex($@"^RuleFor\(c => c\.Request\.{Regex.Escape(key.Name)}(Id)?\)");
        var edit = SourceSites.Apply(path, Site, text, current =>
        {
            var (ctor, reason) = SourceSites.Method(SourceSites.Parse(current), $"AddEdit{entity.Name}Validator", $"AddEdit{entity.Name}Validator");
            return ctor is null ? Spot.Fail(reason!) : SourceSites.Statements(current, ctor.Body, s => field.IsMatch(s.ToString()));
        }, newRule, oldRule is not null);
        if (edit.Text is { } changed && SourceSites.Method(SourceSites.Parse(changed), $"AddEdit{entity.Name}Validator", $"AddEdit{entity.Name}Validator").Method is { Body.Statements.Count: 0 })
        {
            plan.Delete(path);
            return;
        }

        if (edit.Text is { } withRule && @new?.Type == PropertyType.Url && !withRule.Contains("bool BeAWebAddress(", StringComparison.Ordinal)
            && SourceSites.Method(SourceSites.Parse(withRule), $"AddEdit{entity.Name}Validator", $"AddEdit{entity.Name}Validator").Method is { } constructor)
        {
            edit = edit with { Text = withRule.Insert(SourceSites.LineAfter(withRule, constructor.Span.End), CommandFiles.WebAddress.ReplaceLineEndings("\n")) };
        }

        // the last url rule gone, the generated BeAWebAddress goes too
        var webAddress = CommandFiles.WebAddress.ReplaceLineEndings("\n");
        if (edit.Text is { } withoutRule && !withoutRule.Contains(".Must(BeAWebAddress)", StringComparison.Ordinal) && withoutRule.Contains(webAddress, StringComparison.Ordinal))
        {
            edit = edit with { Text = withoutRule.Replace(webAddress, string.Empty, StringComparison.Ordinal) };
        }

        plan.Add(edit);
    }

    // Fields(...) of the global search: the line comes with the first text property and goes with the last
    private static void GlobalSearch(EditPlan plan, ExistingEntity entity, PropertySpec? old, PropertySpec? @new, EntityModel after)
    {
        const string Site = "global search field";
        var (path, name) = (entity.Files.ModuleClass, entity.Name);
        var (had, has) = (old is not null && EntityModel.IsText(old), @new is not null && EntityModel.IsText(@new));
        if (!had && !has)
        {
            return;
        }

        var text = plan.Text(path);
        if (text is null)
        {
            plan.Add(SiteEdit.NotChanged(path, Site, SourceSites.Missing));
            return;
        }

        var services = SourceSites.Method(SourceSites.Parse(text), ServerFiles.ModuleClass(entity.Files.App, entity.Module), "ConfigureServices").Method?.Body;
        var searches = services?.Statements.Where(s => s.ToString().StartsWith($"context.Services.AddGlobalSearch<{name}>(", StringComparison.Ordinal)).ToList() ?? [];
        var key = (old ?? @new)!;
        if (searches.Count > 1)
        {
            plan.Add(SiteEdit.NotChanged(path, Site, SourceSites.Times(searches.Count)));
            return;
        }

        if (searches.Count == 0)
        {
            var registrations = services?.Statements.Where(s => s.ToString().StartsWith($"context.Services.AddODataEntity<{name}>(", StringComparison.Ordinal)).ToList() ?? [];
            if (had || registrations.Count != 1)
            {
                plan.Add(SiteEdit.NotChanged(path, Site, had || registrations.Count == 0 ? SourceSites.NotFound : SourceSites.Times(registrations.Count)));
                return;
            }

            var line = ServerFiles.GlobalSearch(entity.Model(SpecIndex.Empty, [@new!]));
            plan.Add(SiteEdit.Changed(path, Site, text.Insert(SourceSites.LineAfter(text, registrations[0].Span.End), line)));
            plan.Add(SourceSites.Using(path, plan.Text(path), "Coworkee.OData.GlobalSearch", before: "Microsoft."));
            return;
        }

        var fields = searches[0].DescendantNodes().OfType<InvocationExpressionSyntax>().FirstOrDefault(i => i.Expression is MemberAccessExpressionSyntax { Name.Identifier.Text: "Fields" });
        if (fields is null)
        {
            plan.Add(SiteEdit.NotChanged(path, Site, SourceSites.NotFound));
            return;
        }

        var arguments = fields.ArgumentList.Arguments;
        var own = arguments.Count(a => a.ToString() == ServerFiles.SearchField(key));
        if (had && !has && own == 1 && arguments.Count == 1)
        {
            var (start, end) = SourceSites.Range(text, searches[0]);
            plan.Add(SiteEdit.Changed(path, Site, text.Remove(start, end - start)));
            return;
        }

        plan.Add(SourceSites.Apply(path, Site, text, current =>
        {
            var body = SourceSites.Method(SourceSites.Parse(current), ServerFiles.ModuleClass(entity.Files.App, entity.Module), "ConfigureServices").Method!.Body!;
            var call = body.Statements.Single(s => s.ToString().StartsWith($"context.Services.AddGlobalSearch<{name}>(", StringComparison.Ordinal))
                .DescendantNodes().OfType<InvocationExpressionSyntax>().First(i => i.Expression is MemberAccessExpressionSyntax { Name.Identifier.Text: "Fields" });
            var earlier = Earlier(entity, key);
            return SourceSites.List(call.ArgumentList.Arguments, a => a.ToString() == ServerFiles.SearchField(key), call.ArgumentList.OpenParenToken.Span.End,
                after: a => earlier.Any(q => a.ToString() == $"e => e.{q}"));
        }, has ? ServerFiles.SearchField(@new!) : null, had));
    }
}
