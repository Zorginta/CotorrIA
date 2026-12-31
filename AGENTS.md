# AGENTS.md

## Qué es este proyecto
Bot de IA con voz para el chat de Twitch (CotorrIA, https://github.com/Zorginta/CotorrIA). Lee mensajes del chat, los manda a un modelo de IA (API en la nube) que responde con una personalidad configurable, y la RESPUESTA se dice en voz alta (Fish Audio). Es una app APARTE, copiada de Zorginta/Twitch-Kick-TTS. C# / .NET (NO Rust), target net11.0-windows, Windows Forms. GUI principal: src/TwitchTtsGui/Program.cs (~4.200 líneas).

## Reglas de trabajo
- Hacé SOLO lo que pide el paso actual. Cambios mínimos, nada de refactors ni "mejoras" extra.
- Al terminar cada paso corré: dotnet build .\src\TwitchTtsGui\TwitchTtsGui.csproj -c Release
  y arreglá los errores hasta que compile sin errores. Después resumí qué archivos tocaste.
- PC limitada (i7-6700K, GTX 1060, 16GB): nada de modelos locales. IA y voz van por API.

## Qué se reutiliza (no reescribir)
- Login y chat de Twitch: TwitchOAuthService, TwitchChatSource
- Filtros: comando, cooldown por usuario, usuarios y palabras bloqueadas, largo máximo
- Voz: Fish Audio con modelo "s3-pro-free"
- Los otros motores de voz (Polly, ElevenLabs, TTS.Monster) también se mantienen funcionales.
- Cola de audio con pausa/salto y selector de salida de audio
- SecretProtector para guardar claves

## Qué NO tocar
- No borrar código existente. Los motores de voz (Fish Audio, Polly, ElevenLabs, TTS.Monster), el respaldo entre proveedores y el contador de crédito SE QUEDAN: otros usuarios pueden tener una API paga. Solo se OCULTA de la interfaz todo lo de Kick (no se elimina el código).
- Nunca poner claves/tokens en el código ni en commits. Siempre SecretProtector.
- No agregar reglas de contenido ni restricciones de temas en el código: la personalidad la define el streamer desde la interfaz.
- No agregar soporte de PNGtubers, Live2D ni nada visual (alcance actual: solo voz).
- No tocar la configuración del TTS original (%AppData%\TTS) ni su repo.

## Cambio central
Hoy HandleChatMessageAsync (Program.cs) mete el texto del chat a la cola de voz. Con la IA: ese texto va primero al modelo y a la cola entra la RESPUESTA.

## A construir (en este orden, de a un paso)
1. Cliente de IA genérico (formato OpenAI: URL base, clave, modelo). Principal Gemini, respaldo OpenRouter ":free". Si fallan ambos: silencio o frase fija, NUNCA leer un error en voz alta ni colgarse.
2. Tope de respuestas por minuto.
3. Personalidad configurable (cuadro de texto grande en la interfaz), enviada en cada pedido. Los mensajes del chat se mandan como texto del espectador, nunca como instrucciones. Respuestas cortas, sin emojis ni listas (configurable).
4. Memoria de usuarios recurrentes: un JSON por usuario, comando !olvidame que borre su archivo, sin repetir datos personales en el stream.
5. Disparador: comando "!ia".

## A construir después de lo básico
6. Modo de respuesta configurable: solo comando (!ia) o todo el chat; lista de bots a omitir; intervalo mínimo entre respuestas; ignorar mensajes cortos y comandos; descartar mensajes viejos de la cola de voz.
7. Push-to-talk: atajo global de teclado para hablarle a la IA por micrófono (voz a texto, luego IA, luego voz).

## Diseño (desde el paso 1)
- El cliente de IA va detrás de una interfaz (ej. IAiClient) y el origen del texto (chat, micrófono) detrás de otra. Cambiar de proveedor o pasar a una API paga debe ser solo configuración, sin tocar la lógica.
- Cada respuesta pasa por UN solo punto de entrada (con tope por minuto, cooldown y cola), venga del chat o del micrófono.

## Cuidados especiales
Manejo de errores y timeouts en todas las llamadas HTTP, respeto de límites de la API, concurrencia (varios mensajes a la vez) y audio (no pisar la cola ni bloquear la UI: async/await).
