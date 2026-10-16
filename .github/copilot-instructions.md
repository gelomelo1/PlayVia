# PlayVia implementation guidance

Before creating or moving a file, read the destination folder's `README.md` and
place the code according to that folder's responsibility. Keep each folder's
README consistent with its contents.

- `PlayVia.Domain/Entities` contains only database-mapped domain entities.
- `PlayVia.Domain/Validations` contains domain/entity-level validation rules.
- `PlayVia.Application/Validations` contains DTO and request validation rules.
- `PlayVia.Application/Dtos` contains use-case-specific request and response
  contracts. Do not expose EF entities or database schemas through the API.
- `PlayVia.Application/Interfaces` defines application-owned service and
  persistence contracts; implementations belong in `Services` or
  `PlayVia.Infrastructure`.
- `PlayVia.Infrastructure/Persistence` owns EF Core configuration and
  migrations. Load navigations explicitly; do not enable lazy loading or
  configure automatic includes.
- `PlayVia.React/src/api/generated` is Orval output and must not be edited by
  hand. Page orchestration belongs in `pages`, reusable UI in `components/Common`,
  and page-specific UI in a matching `components` folder.
