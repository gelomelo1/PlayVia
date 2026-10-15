using PlayVia.Application.Dtos.Games;

namespace PlayVia.Application.Interfaces;

public interface IGameService
{
    Task<IReadOnlyList<GameDto>> GetAllAsync(CancellationToken cancellationToken);

    Task<GameDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken);
}
