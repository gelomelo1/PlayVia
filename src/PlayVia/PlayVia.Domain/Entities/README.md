# Entities

Entities represent persisted domain records and map to database tables. Keep
only database-mapped entity types here; place domain validation policies in
`Domain/Validations`. For example, `Game` derives from the shared `Entity` base
class and is mapped by Infrastructure persistence configuration.
