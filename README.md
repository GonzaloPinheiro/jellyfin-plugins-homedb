# jellyfin-plugins-homedb

Plugins de [Jellyfin](https://jellyfin.org) para [HomeDB](https://github.com/GonzaloPinheiro/HomeDB), mi servidor doméstico.

| Plugin | Qué hace |
| --- | --- |
| [HomeDB Auth](#homedb-auth) | Entrar en Jellyfin con el usuario y la contraseña de HomeDB |

**Requisitos:** Jellyfin 12.4. Para compilar, el SDK de .NET 10.

## HomeDB Auth

Los usuarios se crean solo en HomeDB. La primera vez que alguien entra en Jellyfin, el plugin le crea la cuenta.

```mermaid
sequenceDiagram
    participant D as Dispositivo
    participant J as Jellyfin + plugin
    participant H as HomeDB
    D->>J: Usuario y contraseña
    J->>H: POST api/auth/login
    H-->>J: Correcto
    J->>H: POST api/auth/logout
    Note over J: Crea la cuenta si es la primera vez
    J-->>D: Sesión de Jellyfin
```

- La cuenta nueva ve todas las bibliotecas y puede descargar, pero no borrar. Ser Admin en HomeDB no la hace Admin en
  Jellyfin. Los permisos se cambian después en Jellyfin y se conservan.
- El plugin no guarda contraseñas y cierra la sesión de HomeDB en cuanto la comprueba.
- Las cuentas locales de Jellyfin siguen funcionando con su propia contraseña.

### Instalar

**1.** Compila el plugin. Deja una carpeta `HomeDBAuth` lista para copiar:

```bash
dotnet publish src/Jellyfin.Plugin.HomeDB.Auth -c Release -o HomeDBAuth
```

**2.** Copia la carpeta `HomeDBAuth` dentro de `plugins`, en la configuración de Jellyfin. En Docker es
`/config/plugins/HomeDBAuth`.

**3.** Añade a `ALLOWED_HOSTS` de HomeDB el nombre con el que lo llama Jellyfin. Los hosts se separan con `;`. Con los
dos en el mismo `docker-compose.yml` es `api`:

```
ALLOWED_HOSTS=homedb.example.com;api
```

**4.** Reinicia Jellyfin y HomeDB.

**5.** En Jellyfin, abre **Panel de control → Complementos → HomeDB Auth** y revisa la dirección de HomeDB. Por defecto es
`http://api:8080`.

Conserva una cuenta de administrador local en Jellyfin: es la única que puede entrar si HomeDB no responde.

### Si algo falla

Cuando HomeDB no puede comprobar la contraseña, Jellyfin solo muestra un error de conexión. El motivo está en su log:

| Mensaje | Qué revisar |
| --- | --- |
| `No se ha podido conectar con HomeDB` | HomeDB está apagado, o los dos contenedores no comparten red |
| `HomeDB ha rechazado la petición (400)` | Falta el host en `ALLOWED_HOSTS` |
| `demasiados intentos seguidos (429)` | HomeDB limita los intentos por IP: espera un minuto |
| `La respuesta del login no es la de HomeDB` | La dirección apunta a otro servicio |
| `Jellyfin no admite el nombre de usuario` | Jellyfin solo admite letras, números, espacios y `- ' . _ @ +` |

Si Jellyfin está detrás de un proxy, añádelo en **Redes → Proxies conocidos**. Si no, HomeDB verá a todos con la IP del
proxy y compartirán el límite de intentos.

### Limitaciones

- Borrar a alguien en HomeDB, o cambiarle la contraseña, no cierra las sesiones que tenga abiertas en Jellyfin.
- Si alguien cambia de nombre en HomeDB, se le crea otra cuenta en Jellyfin. Borra la antigua: quien use después ese
  nombre entraría en ella.
- Una cuenta creada por el plugin no tiene contraseña en Jellyfin. Si le cambias el proveedor a «Default», ponle una:
  hasta entonces se podría entrar con la contraseña vacía.

## Desarrollo

```bash
dotnet build jellyfin-plugins-homedb.slnx
dotnet test jellyfin-plugins-homedb.slnx
```

## Licencia

[GPL-3.0](LICENSE), la misma que los paquetes de Jellyfin que usa.
