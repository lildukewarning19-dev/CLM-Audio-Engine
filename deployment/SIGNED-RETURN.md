# Recepción y control del APO firmado (sólo revisión)

Este procedimiento **no firma ni instala nada**. No existe todavía un paquete
firmado ni un proveedor de firma aprobado. El componente y la extensión HS80
se verifican como dos paquetes de controlador separados. Los archivos de
revisión, evidencias privadas y firmas no se incorporan al repositorio.

## 1. Antes de solicitar firma

- Identidad de publicador y componente aprobada según Microsoft; preservar
  las rutas del micrófono y la cadena de efectos original. Confirmar formatos,
  contextos y rutas físicas del HS80. Completar las revisiones pendientes de
  `binding-review.json` con evidencia real, nunca con datos de prueba.
- Revisar exactamente los tres archivos sin firma en una carpeta privada:
  `CLM-ApoComponent.inf`, `CLM-HS80-Extension.inf`, `ClmApo.dll`.
  Registrar sus SHA256 y el commit exacto en `source_commit` del manifiesto aprobado.
- Validar ambos paquetes con InfVerif e Inf2Cat de WDK, y los requisitos
  HLK/PETrust de la ruta autorizada. La prueba sintética del CI no sustituye
  la validación del paquete real. No publicar plantillas compiladas con IDs
  de laboratorio. Mantener los tres archivos originales sin cambios.
- El firmante autorizado realiza la presentación oficial (no se usan claves
  de terceros ni certificados de prueba). Conservar el identificador de
  presentación, huellas de publicación y registro de la entrega.

## 2. Entrada del paquete firmado

Organizar la **copia de revisión** en esta estructura exacta:

```text
returned/
  component/
    CLM-ApoComponent.inf
    ClmApo.dll
    CLM-ApoComponent.cat
  extension/
    CLM-HS80-Extension.inf
    CLM-HS80-Extension.cat
```

Si el proveedor devuelve archivos adicionales, cambios en los INF o cambios
de la DLL más allá del checksum, alineación y firma Authenticode, detenerse:
revisar los cambios con el proveedor, no editar archivos firmados ni
forzar el verificador. La revisión independiente debe confirmar que el
retorno corresponde con la presentación y el commit aprobado.

Crear **fuera de Git** un manifiesto privado con los siguientes campos.
Estos valores intencionalmente incompletos no pasan el verificador:

```json
{
  "schema_version": 1,
  "stage": "pending",
  "source_commit": null,
  "unsigned_review_sha256": null,
  "submission_reference": null,
  "official_publisher": null,
  "reviewer": null,
  "wdk_on_exact_unsigned_candidate_passed": false,
  "signed_return_provenance_reviewed": false,
  "returned_files_sha256": {},
  "signer_cert_sha256": {}
}
```

El manifiesto de retorno sólo puede usar `stage:
official_return_independently_reviewed` tras la revisión real, con ambas
confirmaciones verdaderas; incluir SHA256 del manifiesto original y de los
cinco archivos (claves: rutas relativas con barras `/`). Incluir SHA256
de los certificados X.509 de los dos CAT y la DLL firmada; no es el hash
del binario ni el thumbprint SHA1. El revisor debe obtenerlos del retorno
oficial confiable; no rellenar una aprobación tomando datos de un paquete
de origen desconocido.

## 3. Verificación del retorno en Windows de revisión

PowerShell 7, Python 3, SignTool de Microsoft (SDK/WDK) y Windows con
almacén de certificados normal, acceso a revocación y protecciones activadas.

```powershell
pwsh -File ./deployment/VERIFY_SIGNED_RETURN.ps1 `
  -UnsignedManifest C:\CLMReview\unsigned-review.json `
  -UnsignedRoot C:\CLMReview\unsigned `
  -ReturnedManifest C:\CLMReview\signed-return.json `
  -ReturnedRoot C:\CLMReview\returned
```

Se comprueba el contrato de revisión previo, layout sin archivos extra,
hashes SHA256, igualdad exacta de los INF y del contenido PE de la DLL
(excluye tabla Authenticode, checksum y alineación al firmar); luego
SignTool verifica ambas firmas de catálogo con las políticas de controlador
y Authenticode, la pertenencia de cada archivo a su catálogo, y la firma
embebida de la DLL. Se comparan además los SHA256 de los certificados
revisados. Todo fallo bloquea el paso siguiente; no se instala el APO,
no se importan certificados y no se modifica la seguridad del sistema.

Este control no reemplaza la calificación de hardware/PETrust. Los datos
de prueba de `tests/test_signed_return_gate.py` sólo prueban el comparador
y el rechazo de integridad; no tienen firmas criptográficas válidas.

## 4. Prueba física antes de publicar

- Instalar por primera vez en un entorno Windows de prueba con el HS80,
  con protecciones de Windows activas. Verificar el paquete mediante WDK,
  operación reversible, selección exacta de salida y original conservado.
- Confirmar carga real por el motor de audio, perfil inicialmente desactivado,
  cambios de EQ audibles y medibles, estéreo, latencia, suspensión y reconexión.
  Verificar micrófono y mejoras OEM sin alterar configuraciones ajenas.
- Confirmar desinstalación y recuperación, incluido cambio de salida.
- Tras la prueba física aprobada, empaquetar la interfaz y los dos paquetes
  firmados en un instalador único para los modelos comprobados. No se
  declara compatibilidad de otras marcas por similitud de HWID. El panel y
  DSP comunes no necesitan ser reescritos por marca.

Referencias oficiales:
- https://learn.microsoft.com/windows-hardware/drivers/devtest/signtool
- https://learn.microsoft.com/windows/win32/seccrypto/signtool
- https://learn.microsoft.com/windows-hardware/drivers/dashboard/code-signing-reqs
- https://learn.microsoft.com/windows-hardware/drivers/install/release-signing-a-driver-package-s-catalog-file
