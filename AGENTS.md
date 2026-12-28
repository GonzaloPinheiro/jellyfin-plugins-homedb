# jellyfin-plugins-homedb

Plugins de Jellyfin 12.4 para HomeDB. .NET 10, un proyecto por plugin.
La API de HomeDB está en otro repositorio y no se modifica desde aquí.

## Comandos
- Compilar: `dotnet build jellyfin-plugins-homedb.slnx`
- Tests: `dotnet test jellyfin-plugins-homedb.slnx`

Una tarea está terminada cuando compila y pasan los tests.

## Git
- Se trabaja en `development`. A `main` solo se llega por merge.
- Mensajes de commit en español.

## Código (C#)
- Tipos explícitos, sin `var`.
- Campos privados `_camelCase`; métodos async con sufijo `Async` y `CancellationToken cToken`,
  salvo los que fija una interfaz de Jellyfin.
- DTOs: `class` para peticiones, `record` para respuestas.
- Logging: `ILogger<T>`, el de Jellyfin.
- Comentarios en español, breves.
- Pregunta antes de añadir paquetes NuGet.

## Seguridad
- Contraseñas y tokens no se escriben nunca en el log.
- Si HomeDB no responde o falla, no se deja entrar.

## Tests
- xUnit, sin librerías de mocks ni de aserciones: dobles escritos a mano y `Assert`.
