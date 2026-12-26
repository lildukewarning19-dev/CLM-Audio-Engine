# CLM Setup 0.3.5 — instalador único de Windows 11

**Proyecto preparado, no es un instalador liberado.**
`PendingConfig.cs` bloquea cualquier instalación en el CI público. No contiene
DLL ni INF de controlador, no solicita elevación y no se distribuye como
producto. El CI compila todos los componentes del instalador y prueba la
transacción contra un backend simulado.

La compilación autorizada futura contiene todos los archivos necesarios dentro
de un solo EXE x64. Sólo usa .NET Framework incluido en Windows 11, SetupAPI,
PnPUtil y APIs del sistema; no requiere VB-Cable, Equalizer APO, Python,
Visual Studio, SDK ni WDK en la computadora del usuario. Git, Python, PowerShell 7
y SignTool son herramientas del equipo de revisión/compilación.

## Diseño de la primera versión

- UI de comprobación de dispositivo, instalación y desinstalación en español.
- El resultado final debe tener firma Authenticode del firmante aprobado.
  El EXE verifica su propia firma y el certificado esperado antes de escribir;
  valida SHA256 de cada archivo embebido y firma de los PE. Los CAT y su
  pertenencia al paquete se verifican antes de construirlo y Windows verifica
  el paquete real durante la copia a Driver Store. No se importan raíces ni
  se alteran las políticas de seguridad.
- Sólo se acepta un HS80 conectado con HWID exacto, base Microsoft
  `wdma_usb.inf` versión 10.0.26100.10248, arquitectura AMD64 y build exacto
  de Windows aprobado para la prueba. Este comienzo no limita el DSP a
  Corsair: otras marcas requieren sus propios paquetes/evidencias.
- No se permiten instalaciones/desinstalaciones simultáneas ni se sobrescribe
  un CLM previo ni se adopta un paquete preexistente.
  Se copian interfaz, puente y paquetes a Program Files. Se usa SetupAPI
  para preparar cada paquete y PnPUtil para solicitar su instalación. El
  registro de recuperación guarda sólo los nombres OEM nuevos devueltos por
  Windows; se comprueba su identidad y los hashes en Driver Store.
- Se añade acceso directo al menú Inicio y entrada de desinstalación de
  Windows. No se inicia el panel como administrador. El perfil APO se
  entrega desactivado y el usuario lo activa desde el panel tras comprobar
  la carga y funcionamiento. PnPUtil no confirma por sí mismo el audio.
- Desinstalación: retirar extensión, luego componente; comprobar nombres y
  hashes exactos antes de cada retirada. Sin `/force`, reinicio automático,
  borrado de archivos ajenos o cambios al controlador de base. Si Windows
  pide reiniciar, conservar estado y reintentar después. No eliminar
  perfiles guardados por el usuario.
- Una interrupción en la preparación con identidad OEM no confirmada, una
  modificación de paquetes o una versión anterior no gestionada requiere
  revisión manual y bloquea la eliminación automática. No se hicieron ni
  se prometen pruebas físicas de instalación o recuperación todavía.

## Cuando se reciba la aprobación de firma

1. Confirmar el publicador y componente oficiales de Microsoft. Completar la
   revisión real del modelo, WDK/HLK, requisitos PETrust y firma autorizada
   de los dos paquetes. Seguir [SIGNED-RETURN.md](../deployment/SIGNED-RETURN.md).
   Guardar la revisión y los archivos privados fuera de Git.
2. Compilar interfaz y puente desde el commit revisado y conservar sus
   originales sin firma en una carpeta de tres archivos, incluyendo LICENSE.
   El firmante autorizado devuelve los dos PE firmados y LICENSE sin cambios.
   Registrar los hashes SHA256 de ambos conjuntos y las huellas de los
   certificados del firmante en la revisión privada.
3. Copiar `release-review.pending.json` a una carpeta privada del revisor
   (no editar el manifiesto pendiente de Git) y completar cada dato con la
   evidencia correspondiente. El campo de build es el build de Windows
   observado, no un rango. Autorizar `authorized_signed_lab` sólo tras
   preflight y aprobación del primer ensayo en hardware real. No marcar
   `physical_release_qualified` hasta verificar todas sus pruebas
   efectivas de reproducción, captura, latencia, estabilidad y reversión.
   Ambos modos exigen paquetes oficiales firmados y revisión del código.
4. En un checkout Git sin modificaciones al fuente rastreado, del commit
   exacto aprobado, con PowerShell 7 del equipo de revisión:
   ```powershell
   ./installer/BUILD_INSTALLER.ps1 `
     -ReleaseReview <revision-privada> `
     -UnsignedManifest <revision-paquete-sin-firma> `
     -UnsignedRoot <paquete-sin-firma> `
     -ReturnedManifest <revision-retorno-firmado> `
     -ReturnedRoot <retorno-firmado> `
     -UnsignedApp <app-sin-firma> `
     -SignedApp <app-firmada> `
     -OutputDirectory <directorio-nuevo-privado>
   ```
   El resultado es `CLM-Setup-UNSIGNED.exe` y su índice de contenido. El
   instalador no permite realizar operaciones si no ha sido firmado por el
   certificado especificado en la revisión. Enviar el EXE al firmante
   autorizado (sin modificar su contenido), conservar los originales y
   registrar SHA256 de EXE e índice antes de la entrega.
5. Comprobar el retorno del EXE con `VERIFY_SETUP.ps1`, proporcionando los
   dos SHA256 aprobados del paso anterior. Sólo después de verificar la
   firma y la igualdad del contenido PE se acepta `CLM-Setup.exe`.
   No usar certificados autofirmados, test signing, regsvr32, modo de pruebas
   o desactivación de Secure Boot/HVCI. La compilación de laboratorio requiere
   autorización explícita y no se publica como producto final.
6. Probar el paquete firmado de laboratorio en un Windows de prueba con el
   HS80, verificar carga real, perfiles, captura, cambios de salida,
   reinicio, desinstalación y recuperación. Documentar los resultados y
   obtener aprobación del propietario. Sólo entonces crear y firmar la
   versión de distribución y ampliar la lista a otras familias calificadas.

No se incluye una firma, un proveedor aprobado ni un binario instalable de
producción en GitHub. El estado pendiente no se puede convertir en release
cambiando un indicador en el instalador; requiere revisión, payload firmado,
certificado esperado y firma real del EXE.

Referencias oficiales:
- https://learn.microsoft.com/windows-hardware/drivers/install/preinstalling-driver-packages
- https://learn.microsoft.com/windows-hardware/drivers/devtest/pnputil-command-syntax
- https://learn.microsoft.com/windows/win32/api/setupapi/nf-setupapi-setupcopyoeminfw
- https://learn.microsoft.com/windows/win32/api/setupapi/nf-setupapi-setupgetinfdriverstorelocationw
- https://learn.microsoft.com/windows/win32/api/wintrust/ns-wintrust-wintrust_data
