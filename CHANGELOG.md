# 📝 Changelog

Todos los cambios relevantes de PDF Reader se documentan en este archivo.

El formato sigue [Keep a Changelog](https://keepachangelog.com/es-ES/1.1.0/) y el versionado
sigue la sección 6 de la constitución: `ApplicationDisplayVersion` legible por el usuario y
`ApplicationVersion` entero incremental para Play Store.

## 2026.12.22.00 (2026122200)

### Añadido
- **Pasar de página desplazando en vertical.** Con la página ya al final, un golpe rápido hacia
  arriba lleva a la siguiente, que se abre por arriba; con la página al principio, un golpe rápido
  hacia abajo lleva a la anterior, que se abre por su final para seguir leyendo hacia atrás. Así se
  lee un documento entero solo desplazando, también con zoom o con la página ajustada al ancho.
- Para que no cambie sin querer: el gesto tiene que **empezar** con la página ya en su borde (el que
  solo llega al final se queda en desplazarla), tiene que ser claramente vertical (lo horizontal
  sigue siendo el paso de página lateral de siempre) y rápido al soltar (más de 600 dips/s en los
  últimos 100 ms y al menos 40 dips de recorrido). Un arrastre lento no pasa página.
- La regla vive en `Services/PageFlick.cs`, fuera de la página, y el reloj de los gestos pasa por
  `AppPlatform.Milliseconds` para poder probarla sin dispositivo.
- 19 pruebas nuevas, 334 en total (la regla, la velocidad al soltar y el lector de punta a punta:
  siguiente desde el final, anterior por su final, arrastre lento, golpe que empieza a media página,
  primera página); la cobertura sobre toda la app sube del 93,6 % al 93,7 % (2437 de 2600 líneas
  ejecutables).

### Probado en dispositivo
- En la tableta Samsung (SM-X210, horizontal, ajuste al ancho, con un PDF de 102 páginas) con
  gestos de adb: arrastres lentos hasta el final se quedan en la página; un golpe rápido desde el
  final pasa a la siguiente por arriba; uno rápido a media página solo desplaza; uno rápido hacia
  abajo desde arriba vuelve a la anterior por su final. Queda probarlo a mano con el dedo y en un
  móvil en vertical. No hay proyecto de pruebas de interfaz (`PDFReader.UITests`) donde sumar la E2E.

*English:* Scrolling now turns pages: at the bottom of a page a quick flick up opens the next one
from its top, and at the top a quick flick down opens the previous one from its bottom. A slow drag,
or one that only reaches the edge, just scrolls.

## 2026.12.17.02 (2026121702)

### Corregido
- **Pantalla en negro al volver a la app.** Si Android rehacía la actividad con la app aún en
  memoria (por ejemplo, tras salir del lector y abrirse otra pantalla del sistema encima), la
  biblioteca era la misma página de la ventana anterior y, al reaparecer, pedía iconos a servicios ya
  liberados: `ObjectDisposedException` y la app se quedaba en negro. Ahora cada ventana tiene su
  biblioteca y la anterior deja de escuchar. Visto en la tableta el 2026-12-17.


### Añadido
- **Índice del documento.** Si el PDF trae su propio índice, el botón de la lista de la barra de
  arriba abre un panel con dos pestañas, «Índice» y «Marcadores», y la primera vez sale el índice.
  Cada entrada va sangrada según su nivel y con su página a la derecha; tocarla lleva a esa página y
  cierra el panel. Las que no llevan a ninguna página de este documento (una dirección web, otro
  fichero) se quitan, salvo que agrupen entradas que sí llevan a una: entonces quedan como título,
  sin página y sin hacer nada al tocarlas. Si el documento no tiene índice, el panel es la lista de
  marcadores de siempre.
- El índice se lee en segundo plano, después de enseñar la página y con la misma contraseña con la
  que se abrió el documento. Si no se puede leer (un cifrado que no se admite, un PDF dañado),
  simplemente no hay índice: no sale ningún aviso.
- **Miniaturas de las páginas.** El botón nuevo de la izquierda de la barra de abajo muestra u oculta
  una columna con las páginas en pequeño y su número debajo. La de la página que lees va resaltada y
  la columna se desplaza para que se vea; tocar una lleva a esa página. En tableta y en horizontal la
  columna va al lado de la página, que ocupa el resto; en el móvil en vertical va encima de la página
  y Atrás la cierra. La app recuerda si la dejaste abierta. En la lectura inmersiva se oculta.
- Las miniaturas no frenan la lectura: se dibujan de una en una, pequeñas (160 px), solo las que se
  ven y unas pocas alrededor, y siempre después de la página que estás leyendo. Se guardan como mucho
  60 y se sueltan al cerrar la columna o salir del lector.
- 53 pruebas nuevas, 314 en total (reglas del índice, lectura con PDF de verdad, caché, prioridad del
  dibujo, cargador de miniaturas y el lector de punta a punta); la cobertura sobre toda la app sube
  del 92,1 % al 93,6 % (2384 de 2547 líneas ejecutables).

### Cambiado
- La app lleva por primera vez una biblioteca de PDF de terceros, **PdfPig** (Apache-2.0, .NET puro),
  solo para leer el índice: `PdfRenderer` no lo da. Las páginas las sigue dibujando Android. Inventario
  en el nuevo `THIRD-PARTY-NOTICES.md` y mención en «Acerca de».
- La barra de abajo pasa a una sola fila desde 600 dp de ancho (antes 560), para que quepa el botón
  de las miniaturas.
- El paquete crece unos 1,9 MB por arquitectura (los ensamblados de PdfPig, ya recortados); el DEX no
  cambia (8,25 MB). PdfPig se declara recortable: se comprobó que sus ensamblados recortados del
  Release leen el índice de un PDF de 200 páginas, también cifrado (RC4-128, AES-128 y AES-256).

### Sin probar en dispositivo
- No se ha instalado en ningún móvil: queda probar a mano el índice con PDF reales (también uno
  protegido), las miniaturas con un documento de unas 200 páginas en un móvil de 360 dp en vertical y
  en una tableta en horizontal, y el paquete Release (R8 y recorte) con PdfPig dentro.

*English:* The reader now shows the document's own table of contents, when it has one, in a
"Contents" tab next to the bookmarks, and a thumbnail column on the left that can be shown or hidden
(remembered for next time); tapping an entry or a thumbnail goes to its page.

## 2026.12.17.00 (2026121700)

### Añadido
- **Marcadores por documento.** En el lector, el botón del marcador de la barra de arriba guarda la
  página que estás leyendo con el nombre «Página N» ya escrito, que puedes cambiar; si la página ya
  está marcada, el mismo botón la desmarca, y su dibujo indica en todo momento si lo está. El botón
  de la lista abre los marcadores del documento ordenados por página: tocar uno lleva a su página, y
  cada fila tiene sus botones para cambiarle el nombre y para quitarlo (con confirmación). Atrás
  cierra la lista antes de salir del lector.
- Los marcadores se guardan en el dispositivo, dentro de la biblioteca: quitar un documento de la
  biblioteca quita también sus marcadores.
- El índice propio que traen algunos PDF no se muestra: el motor de Android que usa la app
  (`PdfRenderer`) no da acceso a él.
- 33 pruebas nuevas (reglas, guardado y el lector de punta a punta); la cobertura sobre toda la app
  sube del 91,4 % al 92,1 %.

*English:* Bookmarks per document in the reader: mark the page you are reading with an editable name,
unmark it with the same button, and open the list to jump to, rename or remove a bookmark. Removing a
document from the library removes its bookmarks.


### Cambiado
- **Código DEX reducido con R8** (aviso de Google Play del 2026-12-10: más de 10 MB de DEX sin
  optimizar, plazo 15-2-2027): `AndroidLinkTool=r8` en Release y reglas propias en
  `Platforms/Android/proguard.cfg`. El DEX pasa de 14,8 MB a 8,25 MB. Probada en un móvil real
  con Android 16 (abrir un PDF, pasar página, zoom, búsqueda, giro, biblioteca y Acerca de): sin cierres.
- El paquete lleva también 32 bits (`armeabi-v7a`), para los móviles con Android de 32 bits.

## 2026.12.10.02 (2026121002)

### Añadido
- **Porcentaje de zoom** en la barra del lector, sobre el tamaño en papel (100 % = tamaño real).
- **Ajustar el zoom**: página completa, ajustar al ancho o tamaño real. El ajuste elegido se mantiene
  al pasar página, al girar y la próxima vez que se abre un documento. Ajustada al ancho, la página
  empieza por arriba, se arrastra en vertical y se sigue pasando con el dedo en horizontal.
- **Lectura inmersiva**: la página ocupa toda la pantalla y solo queda la navegación (anterior, ir a
  página, siguiente y salir). También se sale con Atrás.
- En pantallas estrechas la barra del lector va en dos filas.

### Corregido
- **El texto se veía borroso al hacer zoom y al girar la tableta.** El lector redibujaba la página con
  más detalle, pero el cargador de imágenes de MAUI la reducía al tamaño de la vista antes de
  mostrarla. Ahora se pinta con todos sus píxeles, el dibujo sigue al zoom hasta el máximo y, sin
  zoom, coincide píxel a píxel con la pantalla.
- Girar mientras se dibujaba una página dejaba el dibujo con la resolución anterior.
- Con zoom, una coincidencia de la búsqueda podía quedar fuera de la vista.

*English:* Zoom percentage, zoom fits (whole page, fit to width, actual size) and immersive reading in
the reader. Fixed blurry text when zooming in and after rotating the device.

### Quitado
- **Sin versión de Windows** (decisión del 2026-11-25): fuera el destino `net10.0-windows` del
  proyecto con sus propiedades, `Platforms/Windows` (arranque WinUI, manifiestos y el lector con
  `Windows.Data.Pdf`), su registro en `MauiProgram`, el perfil «Windows Machine» y la apertura de PDF
  desde la línea de órdenes, que solo usaba Windows. PDF Reader es solo para Android.

### Corregido
- La rueda de espera del lector podía quedarse puesta sobre una página ya dibujada: si el dibujo
  acababa justo cuando vencían los 150 ms de espera, el encargo de mostrarla llegaba al hilo
  principal después de que se quitara. Ahora se comprueba otra vez al llegar.

### Cambiado
- Lo que no es llamada nativa sale de `Platforms/Android` a código común, sin cambiar lo que hace la
  app: abrir un documento y traducir los errores de `PdfRenderer` (`Services/PdfOpening.cs`), el
  orden de las llamadas a página, mapa de bits y búsqueda (`Services/PagedPdfDocument.cs`) y lo que
  la actividad hace con cada intent, incluido volver a la app que mandó el PDF
  (`Services/IncomingIntent.cs`).

### Pruebas
- 219 pruebas (antes 162): las tres piezas nuevas y casos de error de las pantallas (la lista que no
  carga o falla al refrescar, el borrado que falla, el número de páginas que no se guarda, la
  contraseña mal o cancelada en el lector, dobles toques, la rueda de espera). Cobertura de toda la
  app con la medida común de solo código ejecutable: **91,6 %** (1602 / 1748; antes 81,5 % con
  Windows). `PDFReader.Tests/cobertura.ps1` usa el script común `Mobile/Shared/cobertura-app.py`.

*English:* No Windows version any more: PDF Reader is Android only. Fixed the reader's spinner
staying on screen over a page that had already been drawn. The non-native rules of the Android code
are now shared, tested classes. Tests: 219, 91.6 % of the app's executable lines.

## 2026.10.31.0 (2026103100)

### Cambiado
- **Atrás vuelve a la app que mandó el PDF**: si el PDF se abrió desde otra app («Abrir con», el
  gestor de archivos, el correo…), el botón de atrás, en la biblioteca o en el lector, cierra PDF
  Reader y vuelve a esa app en lugar de mandar toda su tarea al fondo y dejar ver el escritorio.

### Pruebas
- Dos pruebas nuevas del botón de atrás cuando el PDF lo mandó otra app.

*English:* Back now returns to the app that sent the PDF (Open with, file manager, mail…) instead of
sending its whole task to the background.

## 2026.10.11.0 (2026101100)

### Añadido
- Botón de compartir arriba a la derecha del lector: envía el PDF abierto a otra app (correo,
  mensajería, Drive…) con la hoja de compartir del sistema. Se comparte con su nombre de verdad, no
  con el id con el que lo guarda la biblioteca (`Services/DocumentSharing.cs`).

### Pruebas
- 161 pruebas (antes 151): nombre y copia del fichero compartido, y el botón del lector con su
  error.

*English:* New share button at the top right of the reader: sends the open PDF to another app with
the system share sheet, under its real file name.

## 2026.10.02.0 (2026100200)

### Cambiado
- Lo que se repetía en el lector de Android y en el de Windows (una página a la vez, índices
  válidos, documento cerrado, tope de 500 resultados de búsqueda, resaltado solo en su página) pasa
  a `Services/PdfDocumentBase.cs`; cada plataforma solo hace su parte nativa. La copia de los PDF
  que llegan de otras apps o del Explorador, a `Services/IncomingDocuments.cs`, y lo que las
  pantallas piden al dispositivo (selector, correo, navegador, pantalla, diálogos), a
  `Services/AppPlatform.cs`. La app hace lo mismo; así se puede probar.
- El correo de contacto en Android abre el selector del sistema desde la actividad principal.

### Pruebas
- El banco (General §8.6) pasa de 69 a 151 pruebas y ahora recorre las pantallas con su XAML real:
  biblioteca (abrir, importar, contraseña, PDF no válidos, borrar, documentos de otras apps, atrás),
  lector (página guardada, pasar página, zoom, pellizco, arrastre, ir a página, búsqueda y sus
  resultados, errores, cambio de tamaño), contraseña, Acerca de y la comprobación de versión.
  Cobertura sobre toda la app: **84,1 %** (antes 15,0 % con el recuento anterior). No llega al 90 %:
  lo que falta es casi todo código nativo de Android y Windows (plan en el fichero de tareas).

*English:* The rules shared by the Android and Windows renderers, the import of PDFs sent by other
apps and the device services used by the pages are now separate, testable classes; the app behaves
the same. Tests: 151, 84.1 % line coverage of the whole app.

## 2026.09.30.0 (2026093000)

### Corregido
- **Páginas muy alargadas** (un tique, un rollo escaneado): el tope de 12 Mpx del mapa de bits no se
  respetaba cuando el ancho ya estaba en su mínimo de 200 px, y una página así podía pedir cientos de
  megas de memoria y cerrar la app. Ahora se recorta el alto para no pasar del tope.

### Cambiado
- La geometría de página (`Services/PdfPageMath.cs`) y los textos de la lista de la biblioteca
  (`Services/LibraryFormatter.cs`) salen de la plataforma Android y de la página a clases propias,
  sin cambiar lo que muestran, para poder probarlos.

### Añadido
- **Pruebas automatizadas** (General §8.6): proyecto `PDFReader.Tests` (xUnit) con la biblioteca
  (importar, recientes, página y número de páginas, borrar, índice dañado o incompleto, importaciones
  a la vez), idiomas, geometría de página, resaltado de la búsqueda y textos de la lista. Se ejecutan
  con `dotnet test PDFReader.Tests`.

### English
- Very tall pages no longer ask for an oversized bitmap that could run the app out of memory.
- Automated tests for the app logic (`dotnet test PDFReader.Tests`).

## 2026.09.27.0 (2026092700)

### Añadido
- **Un error inesperado ya no cierra la aplicación** (constitución General §6.12): se registra con
  su traza en `crash.log` (carpeta de datos de la app, con tamaño acotado), se avisa en el idioma
  elegido en la aplicación y se sigue. Usa la pieza común `Shared/CrashGuard.cs`.

### Corregido
- **Botón de atrás** (Mobile §7): en Android 16 el «atrás predictivo» hacía que no llegase a las
  páginas (`enableOnBackInvokedCallback="false"`). Ahora, en el lector, con el buscador abierto
  primero lo cierra y si no vuelve a la biblioteca; en la biblioteca la aplicación se oculta sin
  cerrarse. La página de contraseña sigue cancelando con atrás.

## 2026.09.13.0 (2026091300)

### Eliminado
- **Las herramientas de edición del 12-09** (fusionar, dividir, organizar páginas, imágenes,
  contraseñas, numeración, marca de agua, anotar, firmar y exportar) y el nombre «PDF Editor».
  Decisión del autor: la aplicación vuelve a ser solo un lector, tal como estaba antes de
  añadirlas. Se retiran también PDFsharp y las tipografías que traían, y la ficha de Microsoft
  Store que las describía. Se conserva el destino Windows (WinUI) con su renderizador nativo.

## 2026.08.28.0 (202608280)

### Corregido
- **La aplicación abortaba nada más arrancar.** `LibraryPage` pide `UpdateService` por
  constructor y el servicio **no estaba registrado** en `MauiProgram`, así que el contenedor
  reventaba al crear la ventana: `InvalidOperationException: CannotResolveService,
  PDFReader.Services.UpdateService, PDFReader.Pages.LibraryPage`, en `App.CreateWindow`. Se veía
  el splash y la actividad se destruía acto seguido. Es el mismo fallo que tuvo File Manager el
  2026-08-01.

## [2026.08.01.0] - 2026-08-01

`versionCode` 202608010.

### Corregido
- El icono y el splash usaban todavía el rojo `#B3121E` de la marca anterior en el `.csproj`,
  cuando los SVG ya eran del índigo unificado `#3525CD` (su propio comentario lo decía). El fondo
  rojo asomaba detrás del splash.
- `Resources\AppIcon\play_store_icon.png` regenerado desde los SVG actuales: era el icono rojo
  anterior al rediseño del 28-jul y no se correspondía con el que muestra el dispositivo.

## [2026.07.15.0] - 2026-07-15

Versión inicial. `versionCode` 202607150.

### Añadido
- **Lectura de PDF** con `android.graphics.pdf.PdfRenderer`, el renderizador nativo de Android.
  Sin librerías de PDF de terceros, lo que permite distribuir la aplicación bajo licencia MIT
  sin obligaciones adicionales.
- **Navegación por páginas** (anterior/siguiente) e ir a una página concreta.
- **Zoom** hasta 4× con gestos de pellizco y con botones. Cada nivel de zoom se rasteriza de nuevo,
  así que el texto se mantiene nítido.
- **Biblioteca de documentos recientes** con páginas, tamaño y fecha de última lectura.
- **Continuación de lectura**: cada documento reabre por la última página vista.
- **Apertura desde otras aplicaciones** mediante intent `ACTION_VIEW` con MIME `application/pdf`.
- **Español e inglés**, resueltos desde el idioma del sistema con inglés como valor por defecto,
  y selector de idioma en la pantalla "Acerca de".
- **Tema claro y oscuro** automáticos.
- **Pantalla "Acerca de"** con contacto por intent de correo, enlace de apoyo, aviso de privacidad,
  licencia y aviso legal.
- **Icono y splash** propios con la temática de documento PDF.

### Seguridad y privacidad
- **Cero permisos declarados** en el manifiesto (constitución, sección 5: mínimo privilegio).
  Los documentos se eligen con el Storage Access Framework, que concede acceso solo al archivo
  seleccionado.
- **Sin permiso de internet**: se retiraron `INTERNET` y `ACCESS_NETWORK_STATE` que traía la
  plantilla de MAUI, porque la aplicación no accede a la red.
- Los documentos se copian a la carpeta privada de la aplicación; nada sale del dispositivo.

### Decisiones técnicas
- **Sin ViewModels** (desviación consciente de la sección 14 de la constitución): así lo pide el
  documento de requisitos transversales del proyecto. La lógica de presentación vive en el
  code-behind y toda la lógica de negocio permanece en `Services/`, respetando la regla de
  dependencia de la sección 4.
- **El servicio de PDF se llama `IPdfDocumentService`** y no `IPdfRenderService` porque este último
  nombre colisiona con `Microsoft.Maui.Graphics.IPdfRenderService`.
- **Índice de la biblioteca en JSON con serialización generada en compilación**
  (`JsonSerializerContext`), necesaria porque el Release publica con `PublishTrimmed`.
- **Escritura del índice con archivo temporal y movimiento atómico**, para que una interrupción
  no deje la biblioteca truncada.

### Limitaciones conocidas
- Los **PDF protegidos con contraseña** no se pueden abrir: `PdfRenderer` no los descifra.
  La aplicación lo detecta y lo explica al usuario en lugar de fallar en silencio.
- **No hay búsqueda de texto**: `PdfRenderer` rasteriza páginas pero no extrae texto. Añadirla
  exigiría una librería externa cuya licencia habría que revisar frente al requisito MIT.
- El APK de Release se firma con la **clave de depuración**. Antes de publicar en Play hay que
  firmar con el keystore del proyecto y generar un AAB (constitución, sección 7).
