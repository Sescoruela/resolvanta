# Resolvanta

Tu soporte, bajo control.
Incidencias, conocimiento y asistencia de IA en tu propia infraestructura.

[Roadmap de Resolvanta](docs/ROADMAP.md)

## Desarrollo local

Se requiere Node.js 22.12 o posterior dentro de la serie 22 y el SDK de .NET 10.

En una terminal, instala las dependencias de la interfaz, compila y ejecuta sus pruebas.

```sh
npm --prefix src/resolvanta-ui ci
npm --prefix src/resolvanta-ui run build
npm --prefix src/resolvanta-ui test -- --watch=false
```

Ejecuta la interfaz con `npm --prefix src/resolvanta-ui start` y abre `http://localhost:4200`.
En otra terminal, inicia la API con `dotnet run --project src/Resolvanta.Web --urls http://localhost:5080`.
El punto de salud está en `http://localhost:5080/healthz`.

## PostgreSQL local

Copia `.env.example` a `.env` y asigna una contraseña local en `POSTGRES_PASSWORD`.
`docker compose up -d --wait postgres` inicia PostgreSQL con un volumen persistente.
El puerto se publica solo en localhost. Puedes cambiarlo con `POSTGRES_PORT`.

Configura `ConnectionStrings__Resolvanta` en la terminal con los datos de esa instancia. En PowerShell, usa este formato y sustituye los valores locales que hayas cambiado.

```powershell
$env:ConnectionStrings__Resolvanta = 'Host=localhost;Port=5432;Database=resolvanta;Username=resolvanta;Password=<contraseña local>'
dotnet tool restore
dotnet ef database update --project src/Resolvanta.Web
```

Cada instalación configura su propia base mediante esa variable. Ejecuta las migraciones explícitamente al preparar o actualizar la base. La portada y `/healthz` siguen disponibles sin conexión configurada.

## Contenedor

Desde la raíz, construye una imagen que incluye la interfaz y la API.

```sh
docker build -t resolvanta:local .
docker run --rm -p 127.0.0.1:8080:8080 resolvanta:local
```

La portada queda en `http://localhost:8080` y el punto de salud en `http://localhost:8080/healthz`.
