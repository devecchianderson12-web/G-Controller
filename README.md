# G Controller

App mínima para el ratón **G305** (receptor LIGHTSPEED) y los auriculares **G733**, al estilo de G HUB. Portable (un solo `.exe`) o con instalador.

## Qué hace

- **Dispositivos:** tarjetas con foto, batería y estado.
- **G733 · Botón G1:** dos modos, **Predeterminado** y **G-Shift**, con un switch para cambiar. Cada modo tiene su acción: Reproducir/Pausa, Silenciar micrófono, Siguiente/Anterior, Subir/Bajar volumen, Silenciar sonido o Ninguna. Al silenciar el micrófono sale un aviso en pantalla.
- **G733 · Apagado automático** tras 5, 10, 15 o 30 minutos sin sonido (o nunca). Se guarda en el auricular.
- **G733 · Micrófono y voz:** nivel del micrófono, prueba de grabación, preajustes (de fábrica y propios) y procesado de voz: ecualizador de 3 bandas con frecuencia editable (±15 dB), eliminador de ruido (20–400 Hz), reducción de ruido, expansor/bloqueador, eliminación de siseo, compresor (con proporción), limitador y nivel general de salida. La voz procesada se envía a la salida que elijas; para usarla en Discord u OBS hace falta un cable de audio virtual (p. ej. VB-CABLE).
- **G733 · Tono lateral** (0–100 %) e **iluminación** de las dos zonas: Fijo, Respiración, Ciclo de color o Apagado, con color.
- **G305 · DPI** de 200 a 12000 (pasos de 50) con atajos. La tasa de informe se muestra (el ratón la guarda en su memoria interna).
- **Bandeja:** clic derecho muestra cada aparato con `LIGHTSPEED` y su batería, más Dispositivos, Ajustes y Salir.
- **Ventana:** minimizar a la bandeja, maximizar con animación (botón o doble clic en la barra) y cerrar.
- **Ajustes:** iniciar con Windows, iniciar minimizado y buscar actualizaciones.
- **Actualizaciones:** al abrir y cada 6 h busca una release nueva. Si hay, sale un aviso; **Actualizar** baja el `.exe`, lo reemplaza y reinicia la app.

- **Audio (todo Windows):** ecualizador de 10 bandas (31 Hz–16 kHz, ±12 dB), refuerzo de graves (intensidad y corte), envolvente virtual propio (Gaming, Entretenimiento, Música, con intensidad), perfiles (Default, Gaming, Bass Boost, Music, Movie, FPS, Como G HUB, los 6 preajustes de auriculares de G HUB con sus valores exactos y propios: guardar, duplicar, borrar; tus preajustes personalizados de G HUB se importan solos). La lista de perfiles se muestra completa, agrupada como en G HUB (G Controller, Preajustes de G HUB, Personalizados), sin cuadros con barras de desplazamiento. Los preajustes de voz (Radio AM, Broadcaster 1 y 2, Emisora FM, Voz alta/baja) usan los valores exactos de Blue VO!CE del G733 en G HUB, volumen del sistema y del micrófono, filtros de micrófono para todas las apps (ganancia, filtro de graves, EQ de voz), interruptor general, selector de salida/micrófono (prioriza el G733) e indicadores de efectos activos. Ver abajo.

Cierra G HUB mientras usas esta app: si no, los dos controlan los aparatos y el G1 hace dos cosas. La app avisa si G HUB está abierto.

## Uso

En [Releases](../../releases) hay dos opciones:

- **Instalador:** `GController-Setup.exe`. Instala para tu usuario (sin pedir administrador), crea accesos en el menú Inicio y, si querés, en el escritorio. Se desinstala desde Configuración → Aplicaciones sin dejar rastros.
- **Portable:** `GController.exe`. Un solo archivo, se abre directo.

Si algo falla por dentro, la app no se cierra: anota el error en `%LOCALAPPDATA%\GController\errores.log` y sigue funcionando.

Requiere .NET Framework 4.x (ya viene con Windows 10 y 11).

## Audio de todo Windows

El sonido lo procesa [Equalizer APO](https://sourceforge.net/projects/equalizerapo/) (gratis, código abierto), que queda dentro del motor de audio de Windows. G Controller solo escribe su configuración, así que:

- todo lo que suena (juegos, Discord, navegador) pasa por los efectos, sin dispositivo virtual y con latencia casi nula (filtros IIR; la sala del envolvente es una convolución corta);
- si G Controller se cierra, el sonido sigue con los últimos ajustes; con el interruptor general apagado o el perfil Default, el audio es el original;
- hay protección anti-saturación: se baja el volumen previo lo mismo que suben los filtros;
- cada efecto se aplica una sola vez, solo al dispositivo elegido.

Puesta en marcha (una sola vez, requiere administrador):

1. Instalar Equalizer APO y, en su selector de dispositivos, marcar el G733 (salida y micrófono). Reiniciar.
2. En **Audio**, tocar **Conectar**: G Controller agrega una línea `Include: GController\gcontroller.txt` a `config.txt` y crea esa carpeta con permiso de escritura para tu usuario. **Desconectar** la quita y deja el audio original.

**Diagnóstico:** cada vez que cambia algo, G Controller pasa tonos de prueba (60 Hz, 1 kHz, 8 kHz) por el motor de Equalizer APO (`Benchmark.exe`, misma DLL y misma configuración que usa Windows) haciéndose pasar por el dispositivo elegido, y muestra lo medido. Solo dice "Verificado" si el motor carga la configuración para ese dispositivo y los filtros cambian el sonido. El botón **Diagnóstico** muestra cada punto: instalado, dispositivo, registro en post-mix, mejoras de Windows, `config.txt`, coincidencia del dispositivo, errores y medición.

**Dispositivo que cambia de ID:** si Windows vuelve a crear el G733 con otro ID (reinstalar G HUB o el driver, otro puerto USB), G Controller lo detecta al abrir, al guardar y cuando Windows avisa un cambio de dispositivos, y pasa solo al G733 nuevo. Antes la configuración quedaba apuntando al viejo y el sonido salía sin procesar.

**Menos eco en el espacio virtual:** la sala de "Espacio" dejaba reflexiones y una cola de unos -15 dB hasta 100 ms (medido con el motor de Equalizer APO), que se oía como eco, sobre todo en juegos con HRTF propio como CS2. Ahora solo quedan reflexiones tempranas muy cortas en los lados y el centro queda seco: la sensación de espacio se mantiene sin reverberación.

**Configuración en un paso (PC nueva o G733 recreado):** la pestaña Audio detecta si falta conectar Equalizer APO, si no está en la salida o el micrófono elegidos, o si está registrado pero Windows no lo carga (le falta el modo de procesamiento por defecto, pasa al desinstalar G HUB). El botón «Configurar» hace todo de una vez con un solo permiso de administrador: conecta G Controller, instala Equalizer APO en la salida (pre y post-mix) y en el micrófono, guarda los efectos originales como hace Equalizer APO (y los encadena solo si siguen instalados), quita los restos de programas desinstalados y reinicia el audio de Windows, sin reiniciar la PC. En una PC nueva alcanza con instalar Equalizer APO (en su selector no hace falta marcar nada) y tocar «Configurar». El botón «Configurar» está siempre en el recuadro de estado de la pestaña Audio (también cuando todo funciona), para reinstalar cuando quieras: es seguro repetirlo. Cómo sabe G Controller si falla: lee en el registro de Windows si Equalizer APO está en la cadena de efectos del dispositivo y con el modo que Windows carga, y además pasa tonos de prueba por el motor real de Equalizer APO y mide si cambian.

**Actualizaciones sin cartel aparte:** cuando hay una versión nueva, en Ajustes aparece el botón «Actualizar a vX» al lado de «Buscar actualizaciones» y un punto azul en el engranaje. Antes salía una ventana en la esquina y, si estaba abierta, «Buscar actualizaciones» quedaba en «Buscando…» para siempre.

Limitaciones: el envolvente es propio (no es DTS Headphone:X). Con un dispositivo estéreo no hay posicionamiento 7.1 real; si Windows entrega 7.1/5.1 al dispositivo, cada canal se ubica en los dos oídos. Para CS2 conviene el HRTF del juego. Puerta de ruido, compresor, limitador y reducción de ruido del micrófono están en **Micrófono y voz** (necesitan un cable de audio virtual para otras apps). El desinstalador vacía el archivo de G Controller para que no queden efectos.

## Compilar

```bat
build.cmd
```

## Publicar una actualización

1. Cambia `Version` en `src/App.cs` (por ejemplo `1.0.1`).
2. Haz push a `main`.

GitHub Actions (`.github/workflows/build.yml`) compila el portable y el instalador y los sube a la release `v1.0.1` (en cada push la actualiza). Las apps abiertas la ven y muestran el aviso para actualizar.

## Protocolo

HID++ 2.0, reporte largo (`0x11`, 20 bytes): `[0x11, índice, feature, función<<4 | sw, datos…]`.

| Aparato | Interfaz | Features usadas |
|---|---|---|
| G733 (`046D:0AFE`) | colección `FF43/0202`, índice `0xFF` | `0x1F20` batería (mV, fn 0) y apagado automático (minutos, fn 1/2), `0x8010` G-keys, `0x8300` tono lateral, `0x8070` luces |
| G305 (receptor `046D:C53F`) | colección `FF00/0002`, índice 1–6 | `0x1000` batería, `0x2201` DPI, `0x8060` tasa, `0x0005` nombre |

- G1: `0x8010` función 2 con `1` hace que el botón llegue como evento (byte 0 bit 0 = pulsado) en vez de su función de fábrica. Al salir, la app lo devuelve con `0`.
- Batería del G733: voltaje a % con la curva de descarga que trae G HUB.

## Aviso

Proyecto no oficial. No tiene relación con Logitech. Logitech, G HUB, G305 y G733 son marcas de su dueño. Las fotos de los aparatos vienen de G HUB.
