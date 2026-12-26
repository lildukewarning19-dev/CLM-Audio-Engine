# CLM 0.3.5 — Gate de integración y firma

## Integración: candidato físico HS80
- Windows 11 AMD64; modelo USB VID_1B1C&PID_0A88&MI_00;
  candidato wdma_usb.inf / USBAudio / usbaudio.
- Las referencias KS RENDER y CAPTURE pueden compartir una referencia global.
  Efectos WM SFX y MFX existentes y contextos de fábrica en MSFX.
- No asumir que la referencia global, ni el GUID nulo de asociación del endpoint,
  identifica únicamente salida. No sobreescribir FX, MSFX, EP o MSEP.
- Las plantillas .inf.template no se convierten automáticamente a INF. El candidato
  contiene las seis propiedades de fábrica verificadas contra el archivo de origen,
  el contexto WM y un EFX CLM con contexto propio y perfil inicialmente desactivado.
  Una entrada FX puede prevalecer sobre MSFX, por lo que debe conservarse la
  cadena original y los contextos de cada salida. Confirmar categoría de pin
  físico y exclusión de captura; probar con Windows limpio y hardware real.
- La protección interna de 0.3.5 exige eRender y contexto CLM antes de activar
  perfil; no equivale a una vinculación PnP validada ni protege contra una INF
  incorrecta. El perfil inicial sigue desactivado.
- Registrar las familias candidatas en compatibility.json; no habilitar modelos
  no cualificados. Un mismo panel y DLL sirven a todos los paquetes validados.

## Firma y liberación
1. Confirmar identidad de publicador y componente con el proceso oficial de Microsoft.
2. Revisar INF de extensión específico y componente AudioProcessingObject; ejecutar
   InfVerif, Inf2Cat y pruebas WDK/HLK que correspondan. Conservar hashes de binarios.
3. Para la ruta del Hardware Developer Program, un titular de cuenta habilitada
   y certificado EV válido asociado debe autorizar y realizar la presentación.
   No guardar claves privadas, PFX, contraseñas o tokens de firma en GitHub.
   No comprar certificado ni registrar una organización sin autorización.
4. Descargar paquete firmado por el proceso oficial; verificar firma y pertenencia
   de INF/DLL a catálogo, identidad, arquitectura, hash y compatibilidad del modelo.
   Procedimiento de revisión: [SIGNED-RETURN.md](SIGNED-RETURN.md);
   verificador de retorno de sólo lectura: VERIFY_SIGNED_RETURN.ps1.
5. En máquina controlada con Secure Boot e integridad activos, verificar que se
   carga el APO, medir respuesta y latencia; probar micrófono, mejoras OEM,
   cambio de dispositivo, suspensión, bypass y reversión. No iniciar Warzone
   como prueba inicial; no se promete una aprobación del sistema antitrampas.
6. Solo tras éxito, empaquetar instalación y desinstalación CLM en un instalador
   único, con detección de salidas, lista de compatibilidad y recuperación.

## Documentación Microsoft
- https://learn.microsoft.com/windows-hardware/drivers/dashboard/hardware-program-register
- https://learn.microsoft.com/windows-hardware/drivers/dashboard/code-signing-reqs
- https://learn.microsoft.com/windows-hardware/drivers/dashboard/deploying-audio-processing-objects
- https://learn.microsoft.com/windows-hardware/drivers/audio/implementing-audio-processing-objects
- https://learn.microsoft.com/windows-hardware/drivers/audio/windows-11-apis-for-audio-processing-objects
- https://learn.microsoft.com/windows/win32/api/devicetopology/nf-devicetopology-ipart-getsubtype

ESTADO: candidato de asociación escrito y comparación de origen superada.
[Pruebas WDK de laboratorio aprobadas](WDK-FIXTURE-RESULT.md) con identidad
sintética, sin catálogos. La vinculación física efectiva, la validación WDK
del paquete real, la identidad del publicador y la firma oficial siguen
pendientes; no hay instalador.
