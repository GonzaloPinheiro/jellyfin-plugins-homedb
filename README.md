# jellyfin-plugins-homedb

Plugins de [Jellyfin](https://jellyfin.org) para [HomeDB](https://github.com/GonzaloPinheiro/HomeDB), mi servidor doméstico.

> En desarrollo: todavía no hay ninguna versión instalable.

## Plugins

| Plugin | Qué hace | Estado |
| --- | --- | --- |
| `Jellyfin.Plugin.HomeDB.Auth` | Entrar en Jellyfin con el usuario y la contraseña de HomeDB | En desarrollo |

## Requisitos

- Jellyfin 12.4
- Para compilar: SDK de .NET 10

## Compilar y probar

```bash
dotnet build jellyfin-plugins-homedb.slnx
dotnet test jellyfin-plugins-homedb.slnx
```

## Licencia

[GPL-3.0](LICENSE), la misma que los paquetes de Jellyfin que usa.
