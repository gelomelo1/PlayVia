namespace PlayVia.Domain.Enums;

// How a registered feature is used. Query features only read live or recorded
// data, the console feature accepts game commands, and management features
// change the running game server or its content.
public enum FeatureKind
{
    Query = 0,
    Console = 1,
    Management = 2
}
