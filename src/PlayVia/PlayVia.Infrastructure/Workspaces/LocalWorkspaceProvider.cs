using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using PlayVia.Application.Interfaces;
using PlayVia.Infrastructure.Storage;

namespace PlayVia.Infrastructure.Workspaces;

public sealed partial class LocalWorkspaceProvider(
    IOptions<LocalStorageOptions> options) : IWorkspaceProvider
{
    [GeneratedRegex("^[a-z]{1,16}$", RegexOptions.CultureInvariant)]
    private static partial Regex PurposePattern();

    public Task<IWorkspaceDirectory> CreateAsync(
        Guid operationId,
        string purpose,
        CancellationToken cancellationToken)
    {
        if (!PurposePattern().IsMatch(purpose))
        {
            throw new ArgumentException("The workspace purpose is invalid.", nameof(purpose));
        }

        var root = options.Value.ResolveWorkspaceDirectory();
        var name = $"{operationId:N}-{purpose}-{Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(4))}";
        IWorkspaceDirectory workspace = new LocalWorkspaceDirectory(operationId, Path.Combine(root, name));
        return Task.FromResult(workspace);
    }
}
