# SnapLine

Gestor ligero de capturas de pantalla para Windows con un **tendedero flotante orgánico** para tus capturas recientes. Recorta un área, edítala o censura información sensible y cópiala o arrástrala directamente a cualquier aplicación.

![Tendedero flotante de SnapLine](docs/screenshots/clothesline.png)

## Características

- **Captura rápida a resolución nativa**: pulsa `Impr Pant` o `Ctrl + Shift + S` para seleccionar un área (o `Esc` para cancelar). Soporte DPI *Per-Monitor V2* para máxima nitidez en pantallas con escalado y configuraciones multimonitor.
- **Captura con scroll (opcional)**: pulsa `S` en el selector (o elige *Captura con scroll* desde la bandeja) para seleccionar un área, hacer scroll directamente con la rueda/touchpad y empalmar automáticamente la página completa en una sola imagen larga (`Enter` para guardar).
- **Tendedero orgánico flotante**: tus capturas recientes cuelgan de una cuerda curva trenzada con pinzas de madera y balanceo natural. Acerca el puntero al borde superior de la pantalla para desplegarlo cuando lo necesites.
- **Arrastrar y soltar**: arrastra cualquier polaroid directamente hacia navegadores, chats, correo o editores de documentos.
- **Editor de anotaciones en modo oscuro**:
  - **Recuadro (`R`)**, **Cuadro relleno para ocultar información (`B`)**, **Pixelar / censurar (`P`)**, **Círculo (`C`)**, **Línea recta (`L`)**, **Lápiz / dibujo a mano alzada (`D`)**, **Flecha (`A`)** y **Texto (`T`)**.
  - Paleta de 8 colores, selector visual de grosor / tamaño de bloque / fuente, **Zoom** (`Ctrl + Rueda`), **Deshacer (`Ctrl + Z`)**, **Rehacer (`Ctrl + Y`)**, **Copiar (`Ctrl + C`)** y **Guardar (`Ctrl + S`)**.
  - Mantén pulsado `Shift` para trazar líneas/flechas en ángulos de 45°/90° o cuadrados y círculos perfectos.
- **Menú de ajustes completo**: personaliza la carpeta de guardado, formato (`PNG` o `JPEG`), prefijo de archivo, límite de historial, tiempos de auto-ocultado, curvatura de la cuerda, inclinación de las fotos, atajos globales, valores por defecto del editor e inicio automático con Windows.

### Capturas de la aplicación

![Editor de anotaciones de SnapLine](docs/screenshots/editor.png)

![Ventana de ajustes de SnapLine](docs/screenshots/settings.png)

## Descarga y uso

1. Descarga el ejecutable o el archivo `.zip` desde la sección de [Releases](https://github.com/enrelu/SnapLine/releases/latest).
2. Ejecuta `SnapLine.exe` en Windows 10 o Windows 11 (requiere .NET Framework 4.8, incluido en Windows).
3. Pulsa `Impr Pant` o `Ctrl + Shift + S` y arrastra para seleccionar la región a capturar.
4. Haz clic sobre una captura en el tendedero para abrir el editor, o arrástrala directamente a otra aplicación.
5. Desde el icono de la bandeja del sistema puedes realizar una nueva captura, desplegar el tendedero, abrir la carpeta de capturas, acceder a **Ajustes** o salir de la aplicación.

Por defecto, las capturas se guardan en `%APPDATA%\SnapLine\Capturas` (configurable desde **Ajustes → Almacenamiento**). Descolgar una foto del tendedero no elimina el archivo del disco.

## Compilar desde el código fuente

En Windows, ejecuta:

```cmd
build.bat
```

El script utiliza MSBuild de Windows y genera el ejecutable en `bin\Release\SnapLine.exe`.

## Estructura del proyecto

- `Models/` — modelos de captura (`CaptureItem`) y configuración (`AppSettings`).
- `Services/` — captura de pantalla (`CaptureService`), atajos globales (`HotKeyManager`), almacenamiento (`StorageService`) y ajustes (`SettingsService`).
- `Windows/` — selector de recorte (`SnipperOverlayWindow`), tendedero flotante (`ClotheslineWindow`), editor de anotaciones (`AnnotationEditorWindow`) y ventana de ajustes (`SettingsWindow`).
- `App.xaml` / `App.xaml.cs` — ciclo de vida, estilos oscuros compartidos e icono de la bandeja del sistema.

## Licencia

[MIT](LICENSE).
