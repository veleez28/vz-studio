# vzfx

Herramienta interna de VZ Studio: modifica prendas `.ydd` para que brillen de noche (emisivo) o reflejen solo el dibujo.
Basada en CodeWalker.Core (MIT, dexyfex; ver `CodeWalker.Core/NOTICE-CodeWalker.txt`). `sdxm` es una versión mínima de SharpDX.Mathematics.

GitHub la compila sola para Windows (`.github/workflows/vzfx.yml`) y la deja en la release `vzfx`.
Uso: `vzfx.exe trabajo.json` con `{ "ydd", "out", "emissive", "reflect": { "power", "env" }, "ytd": { "dds", "name", "out" } }`.
