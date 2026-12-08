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

## Contenedor

Desde la raíz, construye una imagen que incluye la interfaz y la API.

```sh
docker build -t resolvanta:local .
docker run --rm -p 127.0.0.1:8080:8080 resolvanta:local
```

La portada queda en `http://localhost:8080` y el punto de salud en `http://localhost:8080/healthz`.
