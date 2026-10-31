using PlayVia.Application.Dtos.Servers;

namespace PlayVia.Application.Interfaces;

// The file manager of a server's persistent storage, for its owner only.
// Roots are the named volumes of the server's main container; paths are
// root-relative and validated; nothing reaches the host filesystem.
// Throws ServerRequestException for rejected requests.
public interface IServerFileService
{
    // A directory listing; without a root, the first root is listed.
    Task<ServerFilesDto> ListAsync(
        Guid ownerUserId,
        Guid serverId,
        string? root,
        string? path,
        CancellationToken cancellationToken);

    Task<ServerTextFileDto> ReadTextAsync(
        Guid ownerUserId,
        Guid serverId,
        string root,
        string path,
        CancellationToken cancellationToken);

    // Saves only when the stored file still has the edited version.
    Task<ServerFileChangeResultDto> SaveTextAsync(
        Guid ownerUserId,
        Guid serverId,
        SaveServerTextFileRequest request,
        CancellationToken cancellationToken);

    // Streams the content into the directory; replaces a file only when overwrite is set.
    Task<ServerFileChangeResultDto> UploadAsync(
        Guid ownerUserId,
        Guid serverId,
        string root,
        string directory,
        string fileName,
        Stream content,
        long length,
        bool overwrite,
        CancellationToken cancellationToken);

    // The caller disposes the download, which ends the read in the container.
    Task<ServerFileDownload> OpenDownloadAsync(
        Guid ownerUserId,
        Guid serverId,
        string root,
        string path,
        CancellationToken cancellationToken);

    Task<ServerFileChangeResultDto> CreateDirectoryAsync(
        Guid ownerUserId,
        Guid serverId,
        ServerFilePathRequest request,
        CancellationToken cancellationToken);

    Task<ServerFileChangeResultDto> MoveAsync(
        Guid ownerUserId,
        Guid serverId,
        MoveServerFileRequest request,
        CancellationToken cancellationToken);

    Task<ServerFileChangeResultDto> DeleteAsync(
        Guid ownerUserId,
        Guid serverId,
        ServerFilePathRequest request,
        CancellationToken cancellationToken);
}
