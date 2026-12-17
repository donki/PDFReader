# Avisos de terceros

Inventario de dependencias de terceros (constitución §4). Todas tienen licencia permisiva
(MIT / Apache-2.0) y permiten el uso comercial; no se usa ninguna dependencia con licencia copyleft.

Antes de añadir una dependencia nueva hay que verificar su licencia y registrarla aquí.

| Dependencia | Uso en el proyecto | Licencia | Titular |
|---|---|---|---|
| [Microsoft.Maui.Controls](https://www.nuget.org/packages/Microsoft.Maui.Controls) | Framework de interfaz y APIs de plataforma (`FilePicker`, `Share`, `Preferences`, `Email`, `Browser`) | MIT | Microsoft Corporation |
| [Microsoft.Extensions.Logging.Debug](https://www.nuget.org/packages/Microsoft.Extensions.Logging.Debug) | Trazas de depuración, solo en configuración Debug | MIT | .NET Foundation y colaboradores |
| [PdfPig](https://www.nuget.org/packages/PdfPig) 0.1.16 ([código fuente](https://github.com/UglyToad/PdfPig)) | **Solo para leer el índice** (marcadores propios) de los documentos, que `PdfRenderer` no da: `Services/PdfPigOutlineReader.cs`. Las páginas las sigue dibujando Android. Trae sus ensamblados `UglyToad.PdfPig.*` | Apache-2.0 ([texto](https://www.apache.org/licenses/LICENSE-2.0)) | UglyToad y colaboradores. Nació como adaptación a C# de Apache PDFBox (Apache-2.0, The Apache Software Foundation) |

PdfPig no trae fichero `NOTICE`. Su licencia (Apache-2.0) se cumple citándola aquí y en la
pantalla «Acerca de» de la aplicación, sin modificar la biblioteca.

## APIs del sistema operativo

El renderizado usa `android.graphics.pdf.PdfRenderer` y el resto de APIs de Android; su uso no
contamina la licencia del proyecto (constitución §4).

## Código propio

El resto del código es de desarrollo propio y se publica bajo la licencia MIT del proyecto
(ver [LICENSE](LICENSE)). No se ha forkeado ni vendorizado código de terceros.
