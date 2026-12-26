# CLM Native APO: plan de integración de Windows 11

**Estado: fuente de desarrollo. No es un paquete de controlador instalable.** No se incluye un
archivo INF de instalación global, certificado, DLL compilada ni catálogo firmado. No se modifica
el registro de FxProperties ni se reemplaza un APO de fábrica.

## Identidades CLM (mantener idénticas en las tres capas)

- COM CLSID de ClmApo.dll: `{4F5B84D4-4420-4DCC-AC67-6F52478A34A1}`
- Contexto CAPX: `{73C6F06B-7447-4EDB-8E0D-9F405F142560}`
- Property key del perfil: `{8E91C99D-1711-4C7B-B73A-8E8D40429917},2` (VT_LPWSTR; CLM3)
- Property key de identificación: `{8E91C99D-1711-4C7B-B73A-8E8D40429917},3` (VT_LPWSTR; CLM3)
- El perfil de fábrica debe estar desactivado:
  `CLM3|0|0|45|-3|1700|0|10|0|0|0|0|0|0|0|0|0|0`

## Requisitos para un paquete instalable

1. Compilar y revisar con el SDK/WDK de Windows 11 y las herramientas x64.
   Probar el DSP, la fábrica COM y la negociación de formatos.
2. Identificar un dispositivo físico compatible y su HWID/CHID + INF/base driver.
   Windows usa extensiones de controlador específicas y un componente PnP APO;
   no existe un INF firmado universal para todos los dispositivos. La lista de
   compatibilidad se debe ampliar con pruebas verificadas de USB, jack y Bluetooth.
3. Crear una extensión de la instalación de controlador compatible que vincule el
   componente APO a ese dispositivo sin sustituir el driver original ni su cadena
   de efectos del fabricante. Usar el modelo componentizado y clase
   `AudioProcessingObject` en Windows 11. El INF del componente registra COM y el
   APO usando las claves aisladas y archivos del Driver Store de la documentación.
4. Vincular CLM como efecto de endpoint EFX o modo MFX según los requisitos de
   ese dispositivo y sus efectos existentes; declarar soporte CAPX mediante
   los requisitos de Windows 11. Usar el contexto CAPX y las dos propiedades CLM
   indicadas arriba. La clave de marcador se provisiona en Default; el perfil
   predeterminado se provisiona desactivado. No insertar el efecto por edición
   manual de registro. No sustituir ciegamente los APO existentes.
5. Ejecutar pruebas de certificación HLK (incluidas CAPX, estabilidad y RT):
   formatos 44.1/48/96 kHz, cambio de dispositivo, sleep/resume, comunicación,
   desactivación de mejoras, buffers silenciosos, llamadas Reset/Lock/Unlock,
   efectos OEM, reproducción exclusiva/hardware offload, recuperación y desinstalación.
6. Crear el catálogo con herramientas WDK, firmar/distribuir mediante el proceso
   correspondiente de Microsoft y validar la firma en Windows limpio con
   Secure Boot y protección de integridad activos. No utilizar modos de prueba
   ni certificados raíz no confiables en la PC de producción del usuario.
7. Generar un único instalador CLM que contenga el EXE de interfaz, ClmControl.dll
   y el paquete APO firmado para el conjunto de dispositivos compatibles.
   Seleccionar solo dispositivos soportados y solicitar permisos de administrador
   una vez para la instalación. Si el paquete no corresponde o no es válido,
   abortar sin cambios. Desinstalación debe retirar solo el componente CLM y
   preservar la configuración original del fabricante. La interfaz no necesita
   editar el registro: guarda preferencias vía CAPX por endpoint.
8. Confirmar que Windows carga el APO real en el endpoint, no solo que el contexto
   exista. Medir A/B con señales calibradas y registrar la respuesta, jitter,
   latencia y estabilidad en reproducción real antes de hacer afirmaciones.

## Referencias oficiales

- https://learn.microsoft.com/windows-hardware/drivers/audio/audio-processing-object-architecture
- https://learn.microsoft.com/windows-hardware/drivers/audio/implementing-audio-processing-objects
- https://learn.microsoft.com/windows-hardware/drivers/audio/windows-11-apis-for-audio-processing-objects
- https://learn.microsoft.com/windows-hardware/drivers/dashboard/deploying-audio-processing-objects
- https://github.com/microsoft/Windows-driver-samples/tree/main/audio/sysvad

No se usa ni se distribuye Equalizer APO. El motor DSP es código original CLM.
