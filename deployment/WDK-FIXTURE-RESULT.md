# CLM 0.3.5 — Resultado WDK de laboratorio

**Aprobadas las pruebas de sintaxis y posibilidad de generar catálogo en
un paquete sintético no destinado a hardware real. No es un paquete firmado,
calificado ni instalable.**

- Fecha de revisión: 25 de diciembre de 2026 (America/New_York).
- Código analizado: `3800b4b5a973eac3f322c8ebfec98a2ac60e6f10`.
- Ejecución: https://github.com/lildukewarning19-dev/CLM-Audio-Engine/actions/runs/51886786336
- Compilación y pruebas: https://github.com/lildukewarning19-dev/CLM-Audio-Engine/actions/runs/51886786336/job/160418714422
- WDK: https://github.com/lildukewarning19-dev/CLM-Audio-Engine/actions/runs/51886786336/job/160418919869

| Prueba | Resultado |
|---|---|
| Build x64, controles de revisión, DSP, A/B sintético, COM, exclusión de captura | PASS |
| Integridad del retorno (datos sintéticos, sin firma real) | PASS |
| InfVerif /w y /h: componente | VALID / VALID |
| InfVerif /w y /h: extensión | VALID / VALID |
| Inf2Cat /nocat: componente | PASS, 0 errores, 0 advertencias |
| Inf2Cat /nocat: extensión | PASS, 0 errores, 0 advertencias |
| Calificación del HS80 real / firma oficial / instalación | PENDIENTE |

InfVerif 10.0.26100.4202; reglas de /h de build 10.0.26100;
Inf2Cat 1.0.0519.24, OS 10_NI_X64 y 10_GE_X64 (22H2/24H2).
Se corrigió `SignatureAttributes.PETrust` de acuerdo con la documentación
de Microsoft. InfVerif se verificó individualmente por Authenticode.
Inf2Cat tenía estado Authenticode individual UnknownError en el runner;
únicamente para el ensayo aislado se extrajo de la distribución WDK
10.0.26100.6584 con la firma de autor Microsoft verificada por NuGet
y huellas de certificado oficiales. SHA256 del paquete:
`C393D03DFB640B5C92F546B32F6770EF68CD3AAF691956E7D66D8E2C28A1B55E`.
No se cambió el almacén de certificados ni las protecciones de Windows.

El job de compilación conserva advertencias no bloqueantes LNK4104
(exportaciones COM) y CS0108 (nombre de método del panel). WDK no emitió
errores ni advertencias sobre las dos plantillas de prueba.

La prueba reemplaza los marcadores por un publicador y modelo de laboratorio,
ajenos a los auriculares reales. No genera catálogos, no registra DLL ni
instala controladores. No valida preferencias de fábrica en funcionamiento
ni todas las rutas físicas de captura; no certifica Windows 11 build 26300
ni otras marcas. El campo `wdk_verified` del manifiesto de revisión real
continúa en falso correctamente.

**Próximo paso real:** identidad de publicador y componente autorizada;
revisión física y WDK/HLK exacta, proceso oficial de firma incl. PETrust
cuando corresponda, [verificación del retorno](SIGNED-RETURN.md), prueba
física del HS80, recuperación, y después instalador.
