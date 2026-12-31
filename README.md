# CotorrIA

Bot de IA con voz para el chat de Twitch. Lee los mensajes del chat, responde con la personalidad que define cada streamer y dice la respuesta en voz alta. También se le puede hablar por micrófono manteniendo apretada una tecla (push-to-talk): el audio se transcribe a texto, pasa por la IA y la respuesta se lee en voz alta.

Usa motores de voz para decir en voz alta las respuestas de la IA (del chat y del push-to-talk). La app tiene siete pestañas: **Inicio**, **Personalidad**, **IA**, **Voz**, **Filtros**, **Memoria** y **Logs**. Está basada en la aplicación TTS original (ver Créditos); la integración con Kick está inactiva y oculta en esta versión.

## Qué necesitás

- Para usar la versión publicada: Windows 10/11 x64. El ZIP self-contained incluye .NET 11 y no requiere instalar .NET.
- Para compilar o ejecutar desde el código: .NET 11 SDK (`net11.0-windows`). El ejecutable se llama `CotorrIA.exe`.
  - `dotnet build src\TwitchTtsGui\TwitchTtsGui.csproj -c Release`
- Una cuenta de Twitch (se vincula desde la propia app).
- Una clave API gratuita de Google AI Studio para la IA principal (la app tiene el enlace en la pestaña **IA**).
- Una clave API gratuita de Groq para voz a texto (opcional, solo si usás el micrófono).
- Un motor de voz a elección: Amazon Polly, las voces instaladas de Windows (local), Fish Audio, ElevenLabs o TTS.Monster. Algunos son pagos y requieren su propia clave.

No hacen falta modelos de IA locales: la IA, la voz a texto y los motores de voz en la nube funcionan por API.

## Descargar y ejecutar (versión publicada)

1. Descargar `CotorrIA-1.0.0-win-x64.zip` desde la página de releases del repositorio oficial: https://github.com/Zorginta/CotorrIA/releases/latest
2. Extraer el ZIP completo en una carpeta permanente (por ejemplo, `C:\CotorrIA`). No ejecutar `CotorrIA.exe` desde dentro del ZIP ni desde una carpeta temporal; si se activa **Iniciar con Windows**, la ruta debe ser estable.
3. Ejecutar `CotorrIA.exe`. No requiere instalar .NET ni un instalador. La primera vez crea `%AppData%\CotorrIA`; si existe `%AppData%\Bardeador`, copia los datos faltantes sin borrar ni modificar la carpeta vieja.
4. Configurar Twitch, IA y voz en las pestañas correspondientes. Solo puede haber una instancia abierta.

> **Aviso de Windows SmartScreen**: el ejecutable de CotorrIA no está firmado digitalmente. Al abrirlo, Windows puede mostrar "Windows protegió tu PC" o una advertencia similar. Si el archivo se descargó desde la página oficial de releases de este repositorio, se puede continuar con **Más información** > **Ejecutar de todas formas**. Si el archivo proviene de otro sitio, no ejecutarlo. La advertencia también puede aparecer después de extraer el ZIP, porque Windows conserva la marca de archivo descargado.

Para actualizar:

1. Cerrar CotorrIA.
2. Descargar la nueva Release y reemplazar el contenido de la carpeta de la aplicación. Los datos de `%AppData%\CotorrIA` se conservan.
3. Si se mueve la carpeta de la app y estaba activado **Iniciar con Windows**, desactivarlo y volver a activarlo desde la nueva ubicación.
4. El aviso **Nueva versión disponible** aparece en **Inicio** cuando la Release publicada tiene una versión mayor; el enlace abre la página de la Release.

## Cómo ejecutarla

1. Si trabajás desde el código, compilá en Release:
   - `dotnet build src\TwitchTtsGui\TwitchTtsGui.csproj -c Release`
2. Ejecutá `CotorrIA.exe` (por ejemplo, el que queda en `src\TwitchTtsGui\bin\Release\net11.0-windows\CotorrIA.exe`).
3. Solo puede haber una instancia abierta a la vez. Al minimizar, la ventana se oculta en la bandeja del sistema: el menú del icono tiene **CotorrIA v{versión}**, **Iniciar con Windows**, **Abrir** y **Cerrar**; doble clic en el icono vuelve a mostrar la ventana. No conviene abrir una copia vieja (Bardeador) junto con CotorrIA: si las dos se conectan al mismo chat, responderían las dos.
4. En la barra lateral tenés el botón **Usar tema oscuro** o **Usar tema claro** según el tema activo.

## Proveedores de IA (presets)

En la pestaña **IA**, cada sección (**Principal** y **Respaldo**) tiene un desplegable **Proveedor** con estos presets:

| Proveedor | URL base | Modelo | Conseguir clave | Notas |
| --- | --- | --- | --- | --- |
| Google Gemini | `https://generativelanguage.googleapis.com/v1beta/openai/` | `gemini-3.5-flash-lite` | [Google AI Studio](https://aistudio.google.com/apikey) | Dejar Razonamiento en (por defecto) salvo necesidad. |
| OpenRouter | `https://openrouter.ai/api/v1` | `openrouter/free` | [OpenRouter](https://openrouter.ai/keys) | El filtro Solo gratis probables no lista openrouter/free; el preset completa el modelo. |
| Groq | `https://api.groq.com/openai/v1` | `openai/gpt-oss-20b` | [GroqCloud](https://console.groq.com/keys) | Destildar Solo gratis probables al cargar modelos. |
| Personalizado | — | — | — | URL y modelo libres. |

Elegí **Personalizado** para cualquier otro endpoint compatible con OpenAI. El modelo se puede escribir o cargar con **Cargar modelos** (el filtro **Solo gratis probables** aplica a esa carga). Las claves se guardan cifradas en `aws.protected`, asociadas al proveedor y a la sección (Principal o Respaldo).

## Primeros pasos

1. **Conectar Twitch (pestaña Inicio).** En la sección **Twitch** tocá **Conectar Twitch**. Se abre Twitch en el navegador y la app muestra el diálogo **Vincular cuenta Twitch** con un código: ingresalo si te lo solicita, autorizá el acceso en el navegador y tocá **Aceptar** en el diálogo. El botón cambia a **Desconectar Twitch** cuando la cuenta queda vinculada. Después, en la sección **Chat**, escribí el nombre del canal en **Canal** y tocá **Guardar y reconectar**. El estado debe mostrar **Conectado a #canal como @usuario**.
   - En **Inicio** también tenés el resumen **Consumo de voz este mes: N caracteres / M solicitudes.** y la sección **Cola** con **Sonando**, **En espera** y los botones **Saltar**, **Pausar** (o **Reanudar**) y **Limpiar cola y cooldowns**.
2. **Personalidad (pestaña Personalidad).** Escribí en el cuadro grande cómo querés que hable el bot; se envía en cada pedido y la podés editar o dejar vacía. El botón **Restaurar ejemplo** vuelve al texto de ejemplo. Debajo, en **Notas por usuario**, podés agregar contexto con una línea por usuario (`nombre: nota`). Al terminar, tocá **Guardar**.
3. **Clave de IA (pestaña IA).** En la sección **Principal**, dejá el **Proveedor** en Google Gemini y la **URL base** por defecto, elegí un **Modelo** (podés escribir uno o tocá **Cargar modelos**), pegá tu **Clave API** y verificá con **Probar**. El enlace **¿No tenés clave? Conseguila gratis en Google AI Studio** abre la página para obtenerla. Dejá **Razonamiento** en **(por defecto)** salvo necesidad. Opcionalmente configurá la sección **Respaldo** (por ejemplo, OpenRouter) de la misma forma.
   - En **Disparador y modo de respuesta**, el **Comando para hablar con la IA** viene con `!ia` (tiene que empezar con `!`; si queda vacío o inválido se usa `!ia`). En **Modo de respuesta** elegí **Solo el comando** (por defecto) o **Todo el chat**. En **Todo el chat** también aplican **Mínimo de caracteres (solo Todo el chat)** e **Intervalo mínimo entre respuestas, en segundos (solo Todo el chat)** (0 = apagado).
   - En **Ajustes del modelo** están **Temperatura (creatividad)** (0.0 a 2.0) y **Largo máximo de respuesta (tokens)** (20 a 1000). En **Límites y frase de error** están la **Frase cuando falla la IA (vacía = silencio)**, **Máximo de respuestas por minuto**, **Máximo de respuestas por día** y **Máximo de respuestas por usuario por día** (0 = sin tope). En **Avisos en el chat** podés activar **Escribir avisos en el chat de Twitch**, editar los textos de aviso y usar **Enviar aviso de prueba**. Al terminar, tocá **Guardar**.
4. **Voz (pestaña Voz).** En **Proveedor de voz**, elegí el **Proveedor** (Amazon Polly, Windows (local), Fish Audio, ElevenLabs o TTS.Monster), cargá su clave y su voz/modelo con los botones **Cargar voces** o **Cargar modelos** y los enlaces de cada proveedor. Usá **Probar voz** para escuchar una prueba con la configuración y las claves actuales, sin guardar cambios. En **Voz de respaldo** podés activar **Activar respaldo automático cuando se agote la cuota del proveedor principal**, marcar **Proveedores de respaldo (en orden)** y ordenarlos con **Subir**/**Bajar**.
   - En **Reproducción** están **Salida de audio** (con **Actualizar dispositivos**), **Volumen** (0 a 100) y **Descartar mensajes que esperaron más de (segundos)** (0 = nunca). Al terminar, tocá **Guardar**.
5. **Probar `!ia`.** Con Twitch conectado, la IA guardada y la voz configurada, escribí en el chat de tu canal un mensaje que empiece con `!ia` (por ejemplo, `!ia ¿cómo estás?`). En modo **Solo el comando**, el bot responde cuando el mensaje usa el comando; en modo **Todo el chat**, responde a los mensajes del chat respetando filtros, intervalos y límites. La respuesta se limpia (se quitan enlaces, emojis y listas) y se dice en voz alta. Si la IA falla, se usa la frase fija configurada o se queda en silencio; nunca se lee un error en voz alta. El comando `!olvidame` borra lo que la IA recuerda de ese usuario.
6. **Push-to-talk (opcional, en la pestaña Voz).** En **Micrófono (push-to-talk)** elegí el **Micrófono** (si no aparece, tocá **Actualizar lista**), activá **Activar push-to-talk** y tocá **Elegir tecla** para apretar la tecla que quieras usar (por defecto `Pause`; `Esc` cancela). En **Voz a texto (Groq)** activá **Activar voz a texto (Groq)**, pegá tu **Clave API de Groq** y revisá **URL base**, **Modelo**, **Idioma**, **Palabras que ayudan a la transcripción**, **Umbral de silencio (dBFS, -80 a -10)** y **Mínimo de voz para enviar (ms, 0 a 5000)**; probá con **Probar**. Para que lo que hablás se le mande a la IA y responda por voz, activá **Mandar lo transcripto a la IA y responder por voz**. Tocá **Guardar**. Mantené apretada la tecla mientras hablás y soltala al terminar.
7. **Filtros (pestaña Filtros).** Ajustá **Largo máximo por mensaje** (1 a 1000; por defecto 200), **Palabras prohibidas**, **Usuarios bloqueados** y **Bots ignorados** (listas separadas por comas; por defecto `nightbot` y `streamelements`). Tocá **Guardar**.
8. **Memoria (pestaña Memoria).** En **Historial de respuestas** podés tocar **Actualizar** o **Borrar historial**. En **Memoria de la IA** podés tocar **Borrar memoria** y elegir **Intercambios anteriores que recuerda por usuario (0 = sin memoria)** (0 a 10; por defecto 3); guardá con **Guardar**.
9. **Logs (pestaña Logs).** Tocá **Abrir carpeta de logs** para abrir la carpeta de registros.

## Funciones

- **Disparador configurable**: comando (por defecto `!ia`) y modo **Solo el comando** o **Todo el chat**.
- En modo **Todo el chat**: mínimo de caracteres del mensaje e intervalo mínimo entre respuestas, además de los topes globales.
- **Cooldown por usuario de IA**: segundos entre respuestas del mismo usuario (0 = sin cooldown).
- **Filtros**: bots ignorados, usuarios bloqueados, palabras prohibidas y largo máximo por mensaje.
- **Limpieza de respuestas**: a la respuesta de la IA se le quitan enlaces, emojis y listas antes de leerla.
- **Memoria por usuario**: es independiente del historial; guarda hasta 10 intercambios por usuario y hasta 1000 usuarios en `ai-memory.json` (si hay más, se descartan los menos recientes). La cantidad de intercambios por usuario se ajusta en la pestaña **Memoria**.
- **Notas por usuario**: una línea por usuario (`nombre: nota`) en la pestaña **Personalidad** para dar contexto a la IA.
- Comando `!olvidame`: borra lo que la IA recuerda de ese usuario (tiene su propio cooldown).
- **Avisos opcionales en el chat**: se activan con **Escribir avisos en el chat de Twitch**; incluyen aviso por cooldown, por tope diario y **Avisar al usar !olvidame** (textos configurables; vacío = no se envía). También hay **Enviar aviso de prueba**.
- **Límites**: máximo de respuestas por minuto (por defecto 6), por día (300) y por usuario por día (20); 0 = sin tope. Si la IA falla, se usa una frase fija configurable o se queda en silencio; nunca se lee un error en voz alta.
- **Cola de voz**: descarta mensajes que esperaron más de X segundos (por defecto 45; 0 = nunca) y permite pausar, saltar y limpiar desde la pestaña **Inicio** con **Pausar**/**Reanudar**, **Saltar** y **Limpiar cola y cooldowns**.
- **Proveedores de respaldo** para IA y para voz.
- Tema claro/oscuro con el botón **Usar tema oscuro**/**Usar tema claro**, **Iniciar con Windows** desde el menú de la bandeja y resumen del consumo de voz del mes en **Inicio**.

## AVISOS IMPORTANTES

> **Contenido**: la personalidad la define cada streamer desde la interfaz y la app no trae reglas de contenido fijas. Si se usa humor negro o bardo, es responsabilidad de quien transmite y debe cumplir las normas de Twitch.

> **Privacidad con Google**: los prompts enviados en el plan gratuito de Google AI Studio pueden ser usados por Google para mejorar sus productos; revisá sus términos. No pongas datos sensibles en la personalidad, en las notas por usuario ni en el chat.

> **Voz a texto (Groq)**: el audio del micrófono se envía a Groq para transcribirlo; revisá su política de privacidad. El archivo de audio temporal se borra de tu PC después de transcribir.

> **Voz a texto y ruido**: si el micrófono capta ruido de fondo o una sola palabra corta, el modelo de transcripción puede inventar texto. Se recomienda un micrófono con supresión de ruido y ajustar **Umbral de silencio (dBFS, -80 a -10)** y **Mínimo de voz para enviar (ms, 0 a 5000)** en la pestaña **Voz**. Las palabras de ayuda para la transcripción pueden aparecer en esos casos.

> **Historial**: `ai-history.json` guarda en texto plano en tu PC las últimas preguntas y respuestas de la IA. Es solo un registro para consultar. Podés borrarlo desde la pestaña **Memoria** con **Borrar historial** o eliminando el archivo; **Borrar historial** no borra la memoria.

> **Memoria**: `ai-memory.json` guarda en texto plano en tu PC las últimas preguntas y respuestas de cada usuario que la IA recuerda. Podés borrarla desde la pestaña **Memoria** con **Borrar memoria** o eliminando el archivo. `!olvidame` borra solo al usuario que lo usa.

> **Avisos en el chat**: se envían con el nombre de la cuenta de Twitch vinculada.

> **Teclado global**: el push-to-talk usa un hook de teclado global. Algún antivirus o anticheat de un juego podría marcarlo como sospechoso; revisá las reglas de tu juego antes de usarlo mientras jugás.

> **Límites gratis**: los planes gratuitos de los proveedores tienen límites que pueden cambiar. La app además aplica sus propios topes por minuto y por día.

> **Claves**: las claves API se guardan cifradas en tu PC (archivo `aws.protected`), no en `config.json`.

## Dónde se guardan los datos

Todo en `%AppData%\CotorrIA`. La primera vez que se abre la app se copian automáticamente los datos de `%AppData%\Bardeador` si existen; la carpeta vieja no se borra ni se modifica.

- `config.json`: ajustes de la app (sin claves API).
- `aws.protected`: claves API cifradas para tu usuario de Windows.
- `ai-history.json`: últimas 200 preguntas y respuestas de la IA.
- `ai-memory.json`: lo que la IA recuerda de cada usuario (hasta 10 intercambios por usuario y hasta 1000 usuarios).
- `ai-usage.json` y `ai-user-usage.json`: consumo de la IA y tope por usuario.
- `usage.json` y `stt_usage.json`: consumo de TTS y de voz a texto.
- `cache\`: audio TTS generado.
- `tmp\`: grabaciones temporales del micrófono (se borran al cerrar la app).

## Logs

La app guarda un registro de diagnóstico en `%AppData%\CotorrIA\logs`: un archivo por día (`cotorria-AAAA-MM-DD.log`) y se conservan 7 días. Los archivos viejos con prefijo `bardeador-AAAA-MM-DD.log` se borran con la misma regla. También podés abrir la carpeta desde la pestaña **Logs** con **Abrir carpeta de logs**.

Cada línea anota la hora, el tipo de evento y el código o tipo de error, y el nombre de usuario de Twitch en minúsculas cuando corresponde (si compartís un log, esos nombres van incluidos). Se registran el arranque y el cierre, los errores no atrapados, los fallos de la IA, de voz a texto y de voz, los guardados a disco y el push-to-talk. Cada tipo de error se anota como máximo una vez por minuto; los repetidos se indican con `repetidos=N`.

No se anotan claves, tokens, mensajes del chat, preguntas ni respuestas de la IA, ni textos transcriptos. El log se puede compartir para pedir ayuda.

## Créditos

- Basado en la aplicación TTS original.
- Usa las APIs de Google AI Studio, Groq, Twitch y los motores de voz que elijas.

## Donaciones

- Cafecito: https://cafecito.app/zorginta
- Ko-fi: https://ko-fi.com/zorgintax

## Licencia

Copyright (C) 2026 Zorginta.

Este proyecto se distribuye bajo la licencia GNU General Public License v3.0 (GPL-3.0), sin garantía. El texto completo está en [LICENSE](LICENSE). El paquete publicado incluye además [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt) y la carpeta `THIRD-PARTY-LICENSES` con las licencias y avisos de los componentes de terceros.
