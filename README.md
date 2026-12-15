# MOHAAX Centinela — launcher (cliente)

Programa de Windows que el jugador abre antes de entrar a un servidor MOHAAX.CL.
Escanea los archivos de OpenMoHAA, abre una sesión firmada con el panel del ladder y lanza el juego.

## Compilar
1. Sube esta carpeta a un repo de GitHub (puede ser privado).
2. Pestaña **Actions** → "Compilar launcher" → **Run workflow** (también corre solo en cada push).
3. Al terminar, abre la ejecución: abajo, en **Artifacts**, descarga `Centinela` (contiene `Centinela.exe`).
4. En el resumen de la ejecución aparece el **SHA-256** del exe.

## Backend
Por defecto apunta a `https://ladder-ac-production.up.railway.app` (ver `Centinela.Core/AppInfo.cs`).
Se puede cambiar sin recompilar con la variable de entorno `CENTINELA_BACKEND`.

## Prueba de integración (sin ventana, Linux o Windows)
`dotnet run --project Centinela.SelfTest -- <urlBackend> <userId> <apiKey> <carpetaJuego>`
