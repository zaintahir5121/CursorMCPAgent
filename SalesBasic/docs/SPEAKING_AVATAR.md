# Speaking avatar with Azure Speech and Foundry

This is the setup for the Sales Basic speaking agent. Her portrait sits beside the chat send button. Minimize and maximize signs on the portrait change its size. The microphone on that portrait listens, the sales model answers from the chat and the knowledge notes, and the same answer is spoken. The step-by-step page is `/avatar-guide.html`.

When Azure Speech is configured on a Standard S0 resource, the portrait is the default Azure Speech avatar, Lisa, in the casual-sitting style. The avatar video and voice come from Azure Speech. If the resource is not Standard S0, or the avatar cannot start, the app portrait and the neural voice are used. Azure must also provide:

1. A chat model, so she can answer and remember the buyer.
2. Speech-to-text, so she hears the buyer.
3. Text-to-speech, so she speaks in a neural voice.

Use one of the two speech paths below. Foundry is the first choice when the chat model already lives in Azure AI Foundry. Azure Speech is the fallback, and it can do both listen and speak with one Speech resource.

## What is already running

The Development app already has a Foundry chat deployment, `gpt-4.1`, and embeddings, `text-embedding-3-large`. Those two deployments answer chat. They do not speak and they do not transcribe.

Until a speech deployment or an Azure Speech key is added:

- Chat still answers.
- The portrait still shows beside the chat send button.
- The browser voice speaks the answer.
- Browser speech recognition listens, when the browser supports it.

`GET /api/speech/status` after sign-in reports the live path:

| Field | Meaning |
|---|---|
| `tts` | Neural speech is ready |
| `stt` | Neural listen is ready |
| `provider` | `foundry`, `azure-speech`, or `browser` |
| `voice` | `marin` on Foundry, or `en-US-Ava:DragonHDLatestNeural` on Azure Speech |
| `missing` | What still needs to be deployed or configured |

## Path A — Azure AI Foundry

Use this when the Foundry resource already hosts `gpt-4.1`.

1. Open [Azure AI Foundry](https://ai.azure.com).
2. Open the same project or Azure OpenAI resource that serves Sales Basic chat. The endpoint looks like `https://YOUR-RESOURCE.openai.azure.com/`. A copied URL that ends in `/openai/v1` is trimmed back to that resource root.
3. Go to **Deployments** → **Deploy model**.
4. Deploy **gpt-4o-mini-tts**. Set the deployment name to `salesbasic-tts`. If you use another name, put that name in `AZURE_OPENAI_TTS_DEPLOYMENT`.
5. Deploy **gpt-4o-mini-transcribe**. Set the deployment name to `salesbasic-stt`. If you use another name, put that name in `AZURE_OPENAI_STT_DEPLOYMENT`.
6. Copy **Keys and Endpoint**:
   - Endpoint → `AZURE_OPENAI_ENDPOINT`
   - Key → `AZURE_OPENAI_API_KEY`
7. Optional voice: `AZURE_OPENAI_TTS_VOICE`. The default is `marin`. If that voice is not available, Sales Basic tries `sage`, then `coral`.
8. Restart the API.

Sales Basic looks for these deployment names in order:

- Speak: configured name, then `salesbasic-tts`, `gpt-4o-mini-tts`, `tts`, `tts-hd`
- Listen: configured name, then `salesbasic-stt`, `gpt-4o-mini-transcribe`, `whisper`, `gpt-4o-transcribe`

The speak call sends the chat answer to:

`POST {endpoint}/openai/deployments/{tts-deployment}/audio/speech`

The listen call sends the recorded question to:

`POST {endpoint}/openai/deployments/{stt-deployment}/audio/transcriptions`

Foundry speech uses the same key and endpoint as chat. Do not put that key in the browser. The page calls `/api/speech/speak` and `/api/speech/listen` after sign-in.

## Path B — Azure Speech Services

Use this when Foundry speech models are not deployed, or when you want an Azure HD voice such as `en-US-Ava:DragonHDLatestNeural`.

1. Open [Azure Portal](https://portal.azure.com).
2. Create a resource: **Azure AI services** or **Speech**.
3. Choose the same region you will put in config, for example `eastus`.
4. Open the resource → **Keys and Endpoint**.
5. Copy:
   - Key 1 → `AZURE_SPEECH_KEY`
   - Location/Region → `AZURE_SPEECH_REGION`. The short name `eastus` is preferred. The portal display name `East US` is also accepted.
6. Optional voice: `AZURE_SPEECH_VOICE`. The default is `en-US-Ava:DragonHDLatestNeural`.
7. Restart the API.

With a Speech key and region, Sales Basic can:

- Speak through `https://{region}.tts.speech.microsoft.com/cognitiveservices/v1` using conversational SSML.
- Listen through `https://{region}.stt.speech.microsoft.com/speech/recognition/conversation/cognitiveservices/v1`.

The browser records the buyer, converts the clip to 16 kHz WAV, and posts it to `/api/speech/listen`. The Speech key stays on the server.

If both Foundry speech and Azure Speech are configured, Foundry is used first. Azure Speech is used when the Foundry speech deployment is missing or the Foundry call fails.

## Where to put the values

Local Development reads `SalesBasic/src/SalesBasic.Api/appsettings.Local.json`. That file is gitignored. Do not commit keys.

```json
{
  "SalesBasic": {
    "AzureOpenAiEndpoint": "https://YOUR-RESOURCE.openai.azure.com/",
    "AzureOpenAiApiKey": "YOUR-FOUNDRY-KEY",
    "ChatDeployment": "gpt-4.1",
    "EmbeddingDeployment": "text-embedding-3-large",
    "SpeechTtsDeployment": "salesbasic-tts",
    "SpeechSttDeployment": "salesbasic-stt",
    "SpeechVoice": "marin",
    "AzureSpeechKey": "",
    "AzureSpeechRegion": "",
    "AzureSpeechVoice": "en-US-Ava:DragonHDLatestNeural"
  }
}
```

Environment variables override those settings:

| Variable | Setting |
|---|---|
| `AZURE_OPENAI_ENDPOINT` | Foundry / Azure OpenAI endpoint |
| `AZURE_OPENAI_API_KEY` | Foundry / Azure OpenAI key |
| `AZURE_OPENAI_CHAT_DEPLOYMENT` | Chat deployment, currently `gpt-4.1` |
| `AZURE_OPENAI_TTS_DEPLOYMENT` | Speech deployment name |
| `AZURE_OPENAI_STT_DEPLOYMENT` | Transcribe deployment name |
| `AZURE_OPENAI_TTS_VOICE` | Foundry voice |
| `AZURE_SPEECH_KEY` | Azure Speech key |
| `AZURE_SPEECH_REGION` | Azure Speech region |
| `AZURE_SPEECH_VOICE` | Azure Speech voice |

On a hosted app, put the same names in the app secrets or App Service configuration, then restart.

## Check that speech is live

1. Start the API and sign in.
2. Call `GET /api/speech/status`.
3. `provider` should be `foundry` or `azure-speech`, and both `tts` and `stt` should be true.
4. `POST /api/speech/speak` with `{ "text": "Agentforce helps sellers prepare for the next meeting." }` should return MP3 audio.
5. Open the chat, click **Speak with Sales Basic**, and ask a question. She should answer in the neural voice, and the mouth should move with that audio.

If status still says `browser`, the speech deployment name does not match, the key is empty, or the API was not restarted.

## How a spoken turn works

1. The buyer clicks the microphone on the portrait beside the chat send button.
2. The browser asks for the microphone.
3. When neural listen is ready, the page records until the buyer pauses, then sends WAV audio to `/api/speech/listen`.
4. The transcript is sent to `/api/chat/message` with `channel: "voice"`.
5. The coordinator loads remembered buyer facts, recent turns, survey answers, and product notes.
6. The Foundry chat model answers as the sales agent.
7. The page posts that answer to `/api/speech/speak` and plays the audio.
8. The portrait mouth follows the audio level and the spoken words.
9. If the buyer talks over her, playback stops and she listens again.

Typed chat uses the same memory and the same sales answer. Voice turns may be a little longer so the spoken sentence stays natural.

## How she remembers

Sales Basic keeps two records:

- The chat session, including every turn, in SQL Server when SQL is connected.
- Buyer memory, keyed by email when the buyer has shared one, otherwise by company, otherwise by session.

Memory stores name, company, email, headcount, interest, pain, timeline, objections, questions asked, and a short summary. Refreshing the page resumes the same chat. A later visit that includes the same email greets the buyer with what was already said, and later answers use those facts instead of asking again.

SQL Server creates `BuyerMemories` on startup when the table is missing. If SQL Server is not connected, the same memory is stored under the app data folder.

## What makes the sales conversation useful

- She answers the question that was asked, and uses the buyer's company, pain, and earlier turns.
- She does not ask again for a fact that is already remembered.
- A company with 500 or more people can qualify, and the chat keeps that company context.
- Product answers stay short unless the buyer asks for more detail.
- Meeting, package, and handoff actions stay available as chips under the answer.
- She does not invent CRM rows, prices, or AG ONE features that are not in the approved notes.

## Production checklist

- Foundry chat deployment is reachable with the configured key.
- Either Foundry TTS and transcribe deployments exist, or Azure Speech key and region are set.
- `/api/speech/status` returns neural `tts` and `stt`.
- SQL Server is connected so sessions and buyer memory survive a restart.
- The site is served over HTTPS in production, because browsers block the microphone on insecure origins other than localhost.
- Keys stay in server configuration. The browser never receives the Foundry key or the Speech key.
- `GET /api/health` shows `azureOpenAi: true`, and `azureSpeech: true` when the Speech resource is configured.

## If something fails

| What you see | What to do |
|---|---|
| Status `provider` is `browser` | Deploy the Foundry speech models, or set the Speech key and region, then restart |
| Speak returns 503 | Read `missing` on `/api/speech/status` and match the deployment name |
| Listen returns 503 | Deploy `gpt-4o-mini-transcribe`, or configure Azure Speech |
| Microphone blocked | Allow the microphone for this site. Typing still works, and she can still speak the answer |
| She forgets the buyer after refresh | Confirm the page kept the chat, and that SQL Server or the app data folder is writable |
| She asks for the company again | Share the work email once. Later turns and later visits key memory on that email |
| Mouth moves but the voice is the browser voice | Neural TTS is not ready. Chat still works |
