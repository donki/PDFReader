# 📕 PDF Reader

Lector de PDF para Android desarrollado en .NET MAUI. Sin conexión, **sin ningún permiso** y con los
documentos siempre en el dispositivo.

## Dónde conseguirla

- **Google Play:** https://play.google.com/store/apps/details?id=com.socratic.pdfreader
- **Releases de GitHub** (APK de cada versión): https://github.com/donki/PDFReader/releases

## ✨ Características

### 📖 Lectura
- **Apertura de PDF** desde el selector del sistema o desde cualquier app con "Abrir con"
- **Navegación por páginas** con botones e **ir a página** concreta
- **Pasar página desplazando**: al final de una página, un golpe rápido hacia arriba lleva a la
  siguiente; al principio, uno hacia abajo, a la anterior (por su final). Un arrastre lento solo desplaza
- **Zoom** con gestos de pellizco y con botones, con el porcentaje a la vista
- **Ajuste de la página**: completa, al ancho o a tamaño real
- **Lectura inmersiva** a pantalla completa, solo con la navegación
- **Continúa donde lo dejaste**: recuerda la última página de cada documento
- **Marcadores** por documento: marca la página que lees, ponle nombre y vuelve a ella desde la lista
- **Índice del documento**: si el PDF trae el suyo, sale en la pestaña «Índice» junto a los marcadores,
  sangrado por niveles y con la página de cada entrada; tocar una lleva a ella
- **Miniaturas de las páginas** en una columna a la izquierda que se muestra y se oculta, con la página
  actual resaltada; tocar una lleva a ella. Al lado de la página en tableta y en horizontal, encima en
  el móvil en vertical, y la app recuerda si la dejaste abierta

### 📚 Biblioteca
- **Documentos recientes** ordenados por última lectura
- **Información de cada documento**: páginas, tamaño y cuándo se abrió
- **Eliminación** con confirmación (el archivo original del dispositivo nunca se toca)

### 🎨 Interfaz
- **Diseño de tarjetas** con tema claro/oscuro automático
- **Español e inglés**, detectados del idioma del sistema (inglés como idioma por defecto)
- **Selector de idioma** en la pantalla "Acerca de"

### 🔒 Privacidad
- **Cero permisos**: el manifiesto no declara ninguno
- **Sin acceso a internet**: la app no puede enviar datos aunque quisiera
- **Almacenamiento privado**: los documentos se copian a la carpeta privada de la app

## 🧱 Cómo se renderizan los PDF

El renderizado usa **`android.graphics.pdf.PdfRenderer`**, incluido en Android desde la API 21.
Las páginas no dependen de ninguna librería de PDF de terceros. La única que lleva la app,
**PdfPig** (Apache-2.0, .NET puro), sirve solo para leer el índice del documento, que `PdfRenderer`
no da; se lee en segundo plano y, si no puede (un cifrado que no admite, un PDF dañado), el lector
sigue igual, sin índice y sin avisos. Las licencias están en [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

Cada página se rasteriza bajo demanda al ancho que ocupa en pantalla y al nivel de zoom actual,
por lo que la memoria no crece con la longitud del documento. Las miniaturas se dibujan a 160 px de
ancho y solo las que están a la vista (y unas pocas alrededor), de una en una y siempre después de la
página que se está leyendo; se guardan como mucho 60 y se sueltan al cerrar la columna.

## 🧪 Pruebas

334 pruebas automatizadas (xUnit), sin dispositivo ni red. Además de la lógica (biblioteca sobre una
carpeta temporal, idiomas, geometría de página, cajas de resaltado, textos de la lista, cola y copia
de los PDF que llegan de otras apps, comprobación de versión), cubren lo que antes vivía dentro del
código de Android: cómo se abre un documento y se traducen los errores de `PdfRenderer`
(`Services/PdfOpening.cs`), el orden de las llamadas a la página, el mapa de bits y la búsqueda
(`Services/PagedPdfDocument.cs`) y lo que la actividad hace con cada intent
(`Services/IncomingIntent.cs`). Y recorren las pantallas con su XAML real compilado para `net10.0`
con Microsoft.Maui.Controls: biblioteca (abrir, importar, contraseña, PDF no válidos, borrar,
documentos recibidos, atrás, lista o borrado que fallan), lector (página guardada, pasar página,
zoom, pellizco, arrastre, pasar página desplazando, ir a página, búsqueda, contraseña mal o cancelada, rueda de espera,
errores, cambio de tamaño, ajustes de zoom, lectura inmersiva, marcadores, índice, miniaturas), contraseña y Acerca de.
El índice se prueba además con PDF de verdad que escribe la propia PdfPig en una carpeta temporal. Lo que pediría el dispositivo pasa por
`Services/AppPlatform.cs` y el renderizado nativo lo sustituyen documentos de mentira.

| Fecha | Pruebas | Cobertura de lo instrumentado | Cobertura sobre toda la app | Tiempo del banco |
|---|---|---|---|---|
| 2026-12-22 (2026.12.22.00) | 334 (todas pasan) | 99,7 % (2437 / 2443 líneas) | **93,7 %** (2437 / 2600 líneas ejecutables) | ~54 s (`dotnet test --no-build`) |
| 2026-12-17 (2026.12.17.02) | 315 (todas pasan) | 99,7 % (2384 / 2390 líneas) | **93,6 %** (2384 / 2547 líneas ejecutables) | ~55 s (`dotnet test --no-build`) |
| 2026-12-17 | 261 (todas pasan) | 99,6 % (1889 / 1895 líneas) | **92,1 %** (1889 / 2052 líneas ejecutables) | ~46 s (`dotnet test --no-build`) |
| 2026-12-10 | 228 (todas pasan) | 99,6 % (1724 / 1730 líneas) | **91,4 %** (1724 / 1887 líneas ejecutables) | ~33 s de pruebas |
| 2026-11-25 | 219 (todas pasan) | 99,6 % (1602 / 1607 líneas) | **91,6 %** (1602 / 1748 líneas ejecutables; 91,4 % en otra tanda: algún retardo del lector varía) | ~32 s (`dotnet test --no-build`; el lector espera sus retardos reales) |
| 2026-10-02 | 151 (todas pasan) | 96,9 % (1410 / 1455 líneas) | 84,1 % (1410 / 1676 líneas, recuento anterior) | ~15 s de pruebas |

```bash
dotnet test PDFReader.Tests                        # solo las pruebas
pwsh PDFReader.Tests/cobertura.ps1 [-Detalle]      # pruebas + las dos coberturas + tiempo
```

Cómo se cuenta «toda la app» (constitución General §8.6, desde el 2026-11-25): solo código
ejecutable, con el script común `Mobile/Shared/cobertura-app.py`. De lo que el banco compila cuentan
las líneas que coverlet marca; lo que no compila (`Platforms/Android`, bloques `#if ANDROID`) se
estima con las mismas reglas y cuenta como no cubierto. Queda sin cubrir solo lo nativo de Android:
`AndroidPdfDocumentService` (66 líneas: `PdfRenderer`, mapa de bits, búsqueda de Android 15),
`MainActivity` (79: barras del sistema, intents, selector de correo), `PageImage` (6) y `MainApplication` (5).

## 🚀 Instalación

### Requisitos
- Android 7.0 (API 24) o superior

### Desde código fuente

```bash
dotnet restore
dotnet build -c Debug
```

Ejecutar en un dispositivo o emulador conectado:

```bash
dotnet build -t:Run -f net10.0-android36.0
```

### Generar el APK de publicación

```bash
dotnet publish -c Release -f net10.0-android36.0
```

El paquete se genera en:

```
bin/Release/net10.0-android36.0/publish/com.socratic.pdfreader-Signed.apk
```

> El APK de Release se firma con la clave de depuración por defecto
> (`AndroidKeyStore=false`). Para publicar en Google Play hay que firmarlo con el keystore
> del proyecto y generar un AAB, siguiendo el flujo de la sección 7 de la constitución.

## 🛠️ Desarrollo

### Tecnologías
- **.NET 10.0** y **.NET MAUI**
- **C#**
- **Android SDK** (API 36 de compilación, mínima 24)

### Estructura del proyecto

```
PDFReader/
├── Models/                 # Entidades de datos (PdfDocumentEntry, DocumentListItem)
├── Pages/                  # Páginas de la aplicación (Library, Reader, About)
├── Services/               # Lógica de negocio e interfaces (índice, miniaturas, marcadores…)
├── Platforms/Android/      # Código nativo: PdfRenderer, MainActivity, manifiesto
├── Resources/              # Icono, splash y estilos
└── MauiProgram.cs          # Inyección de dependencias
```

### Arquitectura

- **Sin ViewModels**, por requisito del proyecto: la lógica de presentación vive en el
  code-behind de cada página y toda la lógica de negocio está en `Services/`.
  Es una desviación consciente de la sección 14 de la constitución, documentada en `CHANGELOG.md`.
- **Inyección de dependencias** para todos los servicios y páginas.
- **Solo Android.** El código nativo vive en `Platforms/Android` y se queda en las llamadas a la
  plataforma; las reglas (abrir, errores, orden de las páginas, intents) están en `Services/`. Lo que
  las páginas piden al dispositivo pasa por `Services/AppPlatform.cs`. No hay versión de Windows.

### Servicios

| Servicio | Responsabilidad |
|----------|-----------------|
| `IPdfDocumentService` | Abre PDF y rasteriza páginas (implementado con `PdfRenderer`) |
| `ILibraryService` | Biblioteca: importar, listar, última página, borrar |
| `ILocalizationService` | Textos en español e inglés y preferencia de idioma |
| `PendingDocumentQueue` | Documentos que llegan por intent antes de que la UI exista |
| `IPdfOutlineReader` | Lee el índice del documento (implementado con PdfPig) |

## 📖 Uso

1. **Abre un PDF** con el botón "Abrir un PDF" y elige el archivo en el selector del sistema.
2. **Lee**: pasa páginas con ◀ ▶, haz zoom con pellizco o con ＋ －, y toca el número de página
   para saltar a otra. El botón de las miniaturas (abajo a la izquierda) muestra u oculta la columna
   de páginas, y el de la lista (arriba) abre el índice del documento, si lo tiene, y tus marcadores.
3. **Vuelve a la biblioteca**: el documento queda en la lista y reabre por la última página leída.

También puedes abrir un PDF desde un gestor de archivos o el correo con **"Abrir con → PDF Reader"**.

## 🐛 Solución de problemas

### El PDF no se abre
- Los PDF **protegidos con contraseña** no son compatibles: `PdfRenderer` no puede descifrarlos.
- Un archivo dañado o que no sea un PDF se rechaza al importarlo y no llega a la biblioteca.

### Un documento desapareció de la lista
La biblioteca descarta las entradas cuyo archivo ya no existe (por ejemplo, tras borrar los datos
de la aplicación). El archivo original de tu dispositivo sigue intacto: vuelve a abrirlo.

## 📋 Roadmap

- [ ] Búsqueda de texto dentro del documento (requiere extracción de texto; `PdfRenderer` no la ofrece)
- [ ] Vista continua de páginas con desplazamiento vertical
- [ ] Modo noche para el contenido del PDF

## 📄 Licencia

Este proyecto está licenciado bajo la Licencia MIT - ver el archivo [LICENSE](LICENSE) para más detalles.

## 🙏 Agradecimientos

- **Microsoft** por .NET MAUI
- **AOSP** por `PdfRenderer`, que dibuja las páginas sin dependencias externas
- **PdfPig** (Apache-2.0) por la lectura del índice de los documentos
