# DTOs

Data transfer objects define the minimal data an application use case accepts
or returns. Design response DTOs around their consuming use case rather than
mirroring database entities, and always include the resource `Id` in queried
resource DTOs. API responses must never expose EF entities or database schemas.
