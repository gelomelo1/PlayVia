using System.Text.Json;
using PlayVia.Domain.Enums;

namespace PlayVia.Application.Dtos.Games;

public sealed record CreateServerWithGameDto(
    CreateServerGameDto Game,
    IReadOnlyList<CreateServerDefinitionDto> ServerDefinitions);

public sealed record CreateServerWithDefinitionDto(
    CreateServerGameDto Game,
    CreateServerDefinitionDto ServerDefinition);

public sealed record CreateServerWithVersionDto(
    CreateServerGameDto Game,
    CreateServerDefinitionDto ServerDefinition,
    CreateServerVersionDto Version);

public sealed record CreateServerGameDto(
    Guid Id,
    string Name,
    string Description,
    IReadOnlyList<string> Tags,
    string CoverImage,
    string BannerImage,
    string Genre);

public sealed record CreateServerDefinitionDto(
    Guid Id,
    Guid GameId,
    string Name,
    string Description,
    string Publisher,
    PublisherType PublisherType,
    ServerDefinitionStatus Status,
    IReadOnlyList<CreateServerVersionDto> Versions);

public sealed record CreateServerVersionDto(
    Guid Id,
    string Version,
    string Description,
    ServerDefinitionVersionStatus Status,
    DateTimeOffset PublishedAt,
    int ManifestSchemaVersion,
    IReadOnlyList<string> Tags,
    IReadOnlyList<CreateServerConfigFieldDto> ConfigurationFields,
    string? ConfigurationWarning);

public sealed record CreateServerConfigFieldDto(
    string Id,
    string Label,
    string Type,
    JsonElement Value,
    string Section,
    string? Placeholder,
    IReadOnlyList<CreateServerSelectOptionDto>? Options,
    double? Min,
    double? Max,
    double? Step,
    string? Hint,
    string? Regex,
    string? RegexErrorMessage,
    string? MinErrorMessage,
    string? MaxErrorMessage,
    bool Required,
    string? RequiredErrorMessage);

public sealed record CreateServerSelectOptionDto(string Label, object Value);

public sealed record CreateServerGameEntry(
    Guid Id,
    string ExternalProvider,
    string ExternalGameId,
    IReadOnlyList<CreateServerDefinitionEntry> ServerDefinitions);

public sealed record CreateServerDefinitionEntry(
    Guid Id,
    Guid GameId,
    string Name,
    string Description,
    string Publisher,
    PublisherType PublisherType,
    ServerDefinitionStatus Status,
    IReadOnlyList<CreateServerVersionEntry> Versions);

public sealed record CreateServerVersionEntry(
    Guid Id,
    string Version,
    string Description,
    ServerDefinitionVersionStatus Status,
    DateTimeOffset PublishedAt,
    int ManifestSchemaVersion,
    IReadOnlyList<string> Tags,
    string UserManifestJson);
