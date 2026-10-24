using PlayVia.Application.Dtos.VersionUploads;
using PlayVia.Application.Interfaces;
using PlayVia.Application.Validations;

namespace PlayVia.Application.Services;

// Validates package tokens against field IDs and records their discovered locations.
public sealed class PackageTokenResolver : IPackageTokenResolver
{
    public TokenResolution Resolve(
        UserManifest manifest,
        IReadOnlyList<PackageFile> files,
        IReadOnlyList<PackageFileScan> scans)
    {
        var issues = new List<UploadIssue>();

        if (files.All(file => file.Path != PackageConventions.ComposeFileName))
        {
            issues.Add(new UploadIssue(
                "compose_file_missing",
                $"The package must contain '{PackageConventions.ComposeFileName}' at its root.",
                Path: PackageConventions.ComposeFileName));
        }

        var fieldsById = manifest.Fields.ToDictionary(field => field.Id, StringComparer.Ordinal);
        var occurrencesByField = fieldsById.Keys.ToDictionary(
            id => id,
            _ => new List<(string Path, TokenOccurrence Occurrence)>(),
            StringComparer.Ordinal);

        foreach (var file in scans.OrderBy(item => item.Path, StringComparer.Ordinal))
        {
            var scan = file.Scan;
            if (!scan.IsText && scan.HasAnyToken)
            {
                issues.Add(new UploadIssue(
                    "token_in_unsupported_file",
                    $"'{file.Path}' contains PlayVia token syntax but is not a UTF-8 text file, so it cannot be rendered safely.",
                    Path: file.Path));
                continue;
            }

            foreach (var malformed in scan.Malformed)
            {
                issues.Add(new UploadIssue(
                    "token_malformed",
                    $"Malformed PlayVia token in '{file.Path}' at line {malformed.Line}, column {malformed.Column}. {malformed.Reason} " +
                    $"If the text is literal, escape it as {PlayViaTokenSyntax.EscapeSyntaxDescription}.",
                    Path: file.Path,
                    Line: malformed.Line,
                    Column: malformed.Column));
            }

            foreach (var occurrence in scan.Occurrences.Where(item => !item.IsEscaped))
            {
                var fieldId = occurrence.Identifier[PlayViaTokenSyntax.Prefix.Length..];
                if (occurrencesByField.TryGetValue(fieldId, out var list))
                {
                    list.Add((file.Path, occurrence));
                    continue;
                }

                issues.Add(new UploadIssue(
                    "token_undeclared",
                    $"The token '{PlayViaTokenSyntax.Display(occurrence.Identifier)}' in '{file.Path}' at line {occurrence.Line}, column {occurrence.Column} " +
                    $"does not match a declared field ID. Declare a field with ID '{fieldId}', or escape it as \\{PlayViaTokenSyntax.Display(occurrence.Identifier)} if it is literal text.",
                    Path: file.Path,
                    TokenId: occurrence.Identifier,
                    Line: occurrence.Line,
                    Column: occurrence.Column));
            }
        }

        if (issues.Count > 0)
        {
            return new TokenResolution(null, issues);
        }

        var resolvedFields = manifest.Fields
            .Select(field => new ResolvedManifestField(
                field.Id,
                field.Type,
                occurrencesByField[field.Id]
                    .GroupBy(item => item.Path, StringComparer.Ordinal)
                    .OrderBy(group => group.Key, StringComparer.Ordinal)
                    .Select(group => new ResolvedManifestFile(
                        group.Key,
                        group.OrderBy(item => item.Occurrence.Offset)
                            .Select(item => new ResolvedManifestOccurrence(
                                item.Occurrence.Line,
                                item.Occurrence.Column))
                            .ToArray()))
                    .ToArray()))
            .ToArray();

        var templateFiles = resolvedFields
            .SelectMany(field => field.Files.Select(file => file.Path))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();

        return new TokenResolution(
            new ResolvedManifest(
                1,
                PackageConventions.ComposeFileName,
                PlayViaTokenSyntax.TokenSyntaxDescription,
                PlayViaTokenSyntax.EscapeSyntaxDescription,
                resolvedFields,
                templateFiles),
            []);
    }
}
