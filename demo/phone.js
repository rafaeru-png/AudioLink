const $ = (selector) => document.querySelector(selector);
const params = new URLSearchParams(location.search);
const MAX_PENDING_PACKETS = 8;
const AUDIO_BUFFER_AHEAD_SECONDS = 0.035;
const AUDIO_BATCH_SECONDS = 0.02;
const MAX_AUDIO_SCHEDULE_AHEAD_SECONDS = 0.16;
const TARGET_CAMERA_FPS = 30;
const MIN_ACCEPTABLE_CAMERA_FPS = 24;

// A 720p/30 profile is deliberate: on a phone, a stable 30 fps recording is
// more useful than asking the camera for 1080p and silently receiving 15 fps.
function buildCameraProfiles(facingMode = 'environment') {
  return [
    {
      facingMode: { ideal: facingMode },
      width: { ideal: 1280, max: 1280 },
      height: { ideal: 720, max: 720 },
      frameRate: { ideal: TARGET_CAMERA_FPS, min: MIN_ACCEPTABLE_CAMERA_FPS, max: TARGET_CAMERA_FPS },
    },
    {
      facingMode: { ideal: facingMode },
      width: { ideal: 1280, max: 1920 },
      height: { ideal: 720, max: 1080 },
      frameRate: { ideal: TARGET_CAMERA_FPS, max: TARGET_CAMERA_FPS },
    },
    {
      facingMode: { ideal: facingMode },
      width: { ideal: 960, max: 1280 },
      height: { ideal: 540, max: 720 },
      frameRate: { ideal: TARGET_CAMERA_FPS, max: TARGET_CAMERA_FPS },
    },
    {
      facingMode: { ideal: facingMode },
    },
  ];
}

function setStatus(message, tone = 'amber') {
  const status = $('#phoneStatus');
  if (!status) return;

  const dot = document.createElement('span');
  dot.className = 'status-dot ' + tone;

  const label = document.createElement('strong');
  label.textContent = message;

  status.replaceChildren(dot, label);
}

function setTextIfChanged(element, value) {
  if (element && element.textContent !== value) {
    element.textContent = value;
  }
}

const state = {
  code: params.get('code') || '',
  socket: null,
  connecting: false,
  facingMode: 'environment',
  localStream: null,
  cameraTrack: null,
  wakeLock: null,
  measuredVideoFps: null,
  videoMonitorId: 0,
  audioContext: null,
  audioDestination: null,
  audioWorkletNode: null,
  audioWorkletModuleLoaded: false,
  usingAudioWorklet: false,
  audioFormat: null,
  audioReceived: false,
  lastAudioLive: null,
  nextAudioStart: 0,
  pendingPackets: [],
  audioQueue: [],
  audioQueueFrames: 0,
  recorder: null,
  recordingStream: null,
  recordingPhase: 'idle',
  recordingError: '',
  chunks: [],
  recordingStartedAt: 0,
  recordingTimer: null,
  lastDownloadUrl: null,
  lastRecordedFile: null,
};

$('#phoneCode').value = state.code;
if (!window.isSecureContext && !['localhost', '127.0.0.1'].includes(location.hostname)) {
  $('#phoneHint').textContent = 'A câmera precisa de uma conexão segura. Abra o link recebido do AudioLink.';
}

$('#connectPhone').addEventListener('click', connectPhone);
$('#startRecording').addEventListener('click', startRecording);
$('#stopRecording').addEventListener('click', stopRecording);
$('#switchCamera')?.addEventListener('click', switchCamera);
$('#shareRecording')?.addEventListener('click', shareRecording);
document.addEventListener('visibilitychange', handleVisibilityChange);
window.addEventListener('pagehide', closePhoneSession);

function updateConnectButton() {
  const button = $('#connectPhone');
  if (!button) return;
  const isConnected = state.socket?.readyState === WebSocket.OPEN;
  button.disabled = state.connecting || isConnected;
  button.classList.toggle('is-locked', button.disabled);
  button.textContent = state.connecting
    ? 'Conectando…'
    : isConnected
      ? 'Conectado'
      : state.localStream
        ? 'Reconectar'
        : 'Conectar';
}

async function requestWakeLock() {
  if (!navigator.wakeLock?.request || state.wakeLock) return;
  try {
    state.wakeLock = await navigator.wakeLock.request('screen');
    state.wakeLock.addEventListener?.('release', () => {
      state.wakeLock = null;
    });
  } catch {
    // Nem todos os navegadores/aparelhos permitem Wake Lock sem restrições.
  }
}

function releaseWakeLock() {
  const lock = state.wakeLock;
  state.wakeLock = null;
  lock?.release?.().catch(() => {});
}

function handleVisibilityChange() {
  if (document.visibilityState === 'visible' && (state.socket || state.recordingPhase === 'recording')) {
    requestWakeLock();
    state.audioContext?.resume().catch(() => {});
  }
}

async function connectPhone() {
  if (state.connecting || state.socket?.readyState === WebSocket.OPEN) return;

  state.code = $('#phoneCode').value.trim();
  if (!/^\d{6}$/.test(state.code)) {
    setStatus('Informe o código de 6 dígitos mostrado no PC', 'amber');
    return;
  }

  if (!navigator.mediaDevices?.getUserMedia) {
    setStatus('Este navegador não oferece câmera neste contexto', 'red');
    $('#phoneHint').textContent = 'Abra a página em HTTPS e tente novamente.';
    return;
  }

  state.connecting = true;
  updateConnectButton();
  try {
    await prepareAudioGraph();
    const hasLiveCamera = state.localStream?.getVideoTracks().some((track) => track.readyState === 'live');
    if (!hasLiveCamera) {
      setStatus('Conectando a câmera', 'amber');
      state.localStream = await requestCameraStream(state.facingMode);
      state.cameraTrack = state.localStream.getVideoTracks()[0] || null;
      updateCameraInfo();
      $('#localVideo').srcObject = state.localStream;
      await $('#localVideo').play().catch(() => {});
      startVideoFpsMonitor();
    }
    await connectAudioSocket();
    await requestWakeLock();
    setStatus('Câmera pronta; aguardando áudio do PC', 'amber');
    updateAudioState();
  } catch (error) {
    if (!state.localStream?.getVideoTracks().some((track) => track.readyState === 'live')) {
      stopVideoFpsMonitor();
      state.localStream?.getTracks().forEach((track) => track.stop());
      state.localStream = null;
      state.cameraTrack = null;
    }
    state.socket?.close();
    state.socket = null;
    setStatus('Não foi possível conectar', 'red');
    $('#phoneHint').textContent = error?.message || 'Permita a câmera e tente conectar novamente.';
  } finally {
    state.connecting = false;
    updateConnectButton();
    updateAudioState();
  }
}

async function switchCamera() {
  if (!state.localStream || state.recordingPhase !== 'idle') return;
  const nextFacing = state.facingMode === 'environment' ? 'user' : 'environment';
  const switchButton = $('#switchCamera');
  if (switchButton) switchButton.disabled = true;

  try {
    const newStream = await requestCameraStream(nextFacing);
    const oldStream = state.localStream;
    state.facingMode = nextFacing;
    state.localStream = newStream;
    state.cameraTrack = newStream.getVideoTracks()[0] || null;
    $('#localVideo').srcObject = newStream;
    await $('#localVideo').play().catch(() => {});
    oldStream?.getTracks().forEach((track) => track.stop());
    updateCameraInfo();
    startVideoFpsMonitor();
  } catch (error) {
    $('#phoneHint').textContent = error?.message || 'Não foi possível alternar a câmera neste aparelho.';
  } finally {
    updateRecordingButtons();
  }
}

async function requestCameraStream(facingMode = 'environment') {
  let lastError = null;
  const profiles = buildCameraProfiles(facingMode);

  for (let index = 0; index < profiles.length; index += 1) {
    let stream;
    try {
      stream = await navigator.mediaDevices.getUserMedia({
        video: profiles[index],
        audio: false,
      });
    } catch (error) {
      lastError = error;
      if (!isCameraConstraintError(error)) throw error;
      continue;
    }

    const track = stream.getVideoTracks()[0];
    const settings = track?.getSettings?.() || {};
    const fps = Number(settings.frameRate);
    if (index < profiles.length - 1
      && Number.isFinite(fps)
      && fps > 0
      && fps < MIN_ACCEPTABLE_CAMERA_FPS) {
      stream.getTracks().forEach((streamTrack) => streamTrack.stop());
      lastError = new Error(`A câmera ofereceu somente ${Math.round(fps)} quadros/s neste modo.`);
      continue;
    }

    return stream;
  }

  throw lastError || new Error('A câmera não ofereceu um modo compatível.');
}

function isCameraConstraintError(error) {
  return error?.name === 'OverconstrainedError'
    || error?.name === 'ConstraintNotSatisfiedError';
}

async function prepareAudioGraph() {
  if (state.audioContext) return;
  const AudioContextConstructor = window.AudioContext || window.webkitAudioContext;
  if (!AudioContextConstructor) {
    throw new Error('Este navegador não oferece áudio para a gravação.');
  }

  try {
    state.audioContext = new AudioContextConstructor({ latencyHint: 'interactive' });
  } catch {
    state.audioContext = new AudioContextConstructor();
  }
  state.audioDestination = state.audioContext.createMediaStreamDestination();
  await state.audioContext.resume().catch(() => {});
}

function disconnectAudioWorklet() {
  const node = state.audioWorkletNode;
  state.audioWorkletNode = null;
  state.usingAudioWorklet = false;
  if (!node) return;

  try {
    node.disconnect();
    node.port.close();
  } catch {
    // O contexto pode já estar fechando durante a saída da página.
  }
}

async function configureAudioWorklet() {
  disconnectAudioWorklet();
  const context = state.audioContext;
  if (!context?.audioWorklet
    || typeof AudioWorkletNode !== 'function'
    || !state.audioFormat) {
    return false;
  }

  try {
    if (!state.audioWorkletModuleLoaded) {
      const moduleUrl = new URL('./pcm-worklet.js', location.href).href;
      await context.audioWorklet.addModule(moduleUrl);
      state.audioWorkletModuleLoaded = true;
    }

    const node = new AudioWorkletNode(context, 'audiolink-pcm-output', {
      numberOfInputs: 0,
      numberOfOutputs: 1,
      outputChannelCount: [state.audioFormat.channels],
      processorOptions: {
        channels: state.audioFormat.channels,
        inputSampleRate: state.audioFormat.sampleRate,
      },
    });
    node.connect(state.audioDestination);
    state.audioWorkletNode = node;
    state.usingAudioWorklet = true;
    return true;
  } catch {
    // A few older mobile browsers do not allow AudioWorklet. The scheduled
    // AudioBufferSourceNode path below remains as a compatibility fallback.
    state.audioWorkletModuleLoaded = false;
    disconnectAudioWorklet();
    return false;
  }
}

function connectAudioSocket() {
  return new Promise((resolve, reject) => {
    const scheme = location.protocol === 'https:' ? 'wss' : 'ws';
    const url = scheme + '://' + location.host + '/native-audio?role=phone&code=' + encodeURIComponent(state.code);
    const socket = new WebSocket(url);
    socket.binaryType = 'arraybuffer';
    state.socket = socket;

    socket.onopen = () => {
      updateConnectButton();
      resolve();
    };
    socket.onerror = () => reject(new Error('O servidor local recusou o pareamento.'));
    socket.onclose = (event) => {
      state.socket = null;
      state.audioReceived = false;
      disableRecording('A conexão com o PC foi encerrada.');
      const reason = event?.reason?.trim();
      setStatus(reason || 'Conexão com o PC encerrada', 'red');
      $('#phoneHint').textContent = 'Toque em Reconectar quando o AudioLink estiver ativo no PC.';
      updateConnectButton();
      updateAudioState();
    };
    socket.onmessage = async (event) => {
      if (typeof event.data === 'string') {
        await handleAudioMessage(event.data);
        return;
      }

      try {
        const buffer = event.data instanceof ArrayBuffer
          ? event.data
          : await event.data.arrayBuffer();
        handleAudioPacket(buffer);
      } catch (error) {
        setStatus('O áudio recebido está inválido', 'red');
        $('#recordingMessage').textContent = error?.message || 'Não foi possível receber o áudio do PC.';
        disableRecording('O áudio recebido está inválido.');
      }
    };
  });
}

async function handleAudioMessage(messageText) {
  let message;
  try {
    message = JSON.parse(messageText);
  } catch {
    setStatus('Mensagem do PC inválida', 'red');
    return;
  }

  if (message.type === 'waiting-for-native') {
    setStatus('Conectado; aguardando o áudio do PC', 'amber');
    return;
  }

  if (message.type === 'format') {
    try {
      await configureAudioFormat(message);
      setStatus('Conectado ao PC pela rede local', 'green');
      for (const packet of state.pendingPackets.splice(0)) {
        handleAudioPacket(packet);
      }
    } catch (error) {
      setStatus('Formato de áudio não suportado', 'red');
      $('#recordingMessage').textContent = error?.message || 'O celular não conseguiu preparar o áudio.';
      disableRecording('O formato de áudio recebido não é compatível.');
    }
    return;
  }

  if (message.type === 'native-ended') {
    flushAudioQueue(true);
    state.audioReceived = false;
    disableRecording('O áudio do PC foi interrompido.');
    setStatus('O áudio do PC foi interrompido', 'red');
    updateAudioState();
  }
}

async function configureAudioFormat(message) {
  if (message.encoding !== 'float32le'
    || !Number.isInteger(message.sampleRate)
    || !Number.isInteger(message.channels)
    || message.sampleRate <= 0
    || message.channels <= 0
    || message.channels > 2) {
    throw new Error('O formato de áudio recebido não é compatível com este celular.');
  }

  state.audioFormat = {
    sampleRate: message.sampleRate,
    channels: message.channels,
    encoding: message.encoding,
  };
  clearAudioQueue();
  state.audioReceived = false;
  state.lastAudioLive = null;
  state.nextAudioStart = 0;
  state.usingAudioWorklet = await configureAudioWorklet();
  state.audioContext?.resume().catch(() => {});
  updateAudioState();
}

function handleAudioPacket(arrayBuffer) {
  if (!(arrayBuffer instanceof ArrayBuffer) || arrayBuffer.byteLength === 0) return;
  if (!state.audioFormat || !state.audioDestination || !state.audioContext) {
    if (state.pendingPackets.length >= MAX_PENDING_PACKETS) state.pendingPackets.shift();
    state.pendingPackets.push(arrayBuffer);
    return;
  }

  const bytesPerFrame = state.audioFormat.channels * Float32Array.BYTES_PER_ELEMENT;
  if (arrayBuffer.byteLength % bytesPerFrame !== 0) {
    throw new Error('O bloco de áudio recebido está incompleto.');
  }

  const frameCount = arrayBuffer.byteLength / bytesPerFrame;
  if (frameCount === 0) return;

  if (state.usingAudioWorklet && state.audioWorkletNode) {
    state.audioWorkletNode.port.postMessage(arrayBuffer, [arrayBuffer]);
    markAudioReceived();
    return;
  }

  const input = new Float32Array(arrayBuffer);

  state.audioQueue.push({ samples: input, offsetFrames: 0, frameCount });
  state.audioQueueFrames += frameCount;
  flushAudioQueue();
}

function flushAudioQueue(force = false) {
  if (!state.audioFormat || state.audioQueueFrames <= 0) return;
  const batchFrames = Math.max(1, Math.round(state.audioFormat.sampleRate * AUDIO_BATCH_SECONDS));
  if (!force && state.audioQueueFrames < batchFrames) return;

  const block = takeAudioFrames(state.audioQueueFrames);
  if (block.frameCount === 0) return;
  scheduleAudioBlock(block.samples, block.frameCount);
}

function takeAudioFrames(maxFrames) {
  const channels = state.audioFormat.channels;
  const frameCount = Math.min(maxFrames, state.audioQueueFrames);
  const samples = new Float32Array(frameCount * channels);
  let writtenFrames = 0;

  while (writtenFrames < frameCount && state.audioQueue.length > 0) {
    const packet = state.audioQueue[0];
    const availableFrames = packet.frameCount - packet.offsetFrames;
    const copyFrames = Math.min(availableFrames, frameCount - writtenFrames);
    const sourceStart = packet.offsetFrames * channels;
    const sourceEnd = sourceStart + copyFrames * channels;
    samples.set(packet.samples.subarray(sourceStart, sourceEnd), writtenFrames * channels);
    packet.offsetFrames += copyFrames;
    writtenFrames += copyFrames;

    if (packet.offsetFrames >= packet.frameCount) {
      state.audioQueue.shift();
    }
  }

  state.audioQueueFrames -= writtenFrames;
  return { samples, frameCount: writtenFrames };
}

function scheduleAudioBlock(interleaved, frameCount) {
  const audioBuffer = state.audioContext.createBuffer(
    state.audioFormat.channels,
    frameCount,
    state.audioFormat.sampleRate,
  );
  for (let channel = 0; channel < state.audioFormat.channels; channel += 1) {
    const output = audioBuffer.getChannelData(channel);
    for (let frame = 0; frame < frameCount; frame += 1) {
      output[frame] = interleaved[frame * state.audioFormat.channels + channel];
    }
  }

  const source = state.audioContext.createBufferSource();
  source.buffer = audioBuffer;
  source.connect(state.audioDestination);

  const now = state.audioContext.currentTime;
  if (!Number.isFinite(state.nextAudioStart)
    || state.nextAudioStart < now
    || state.nextAudioStart > now + MAX_AUDIO_SCHEDULE_AHEAD_SECONDS) {
    state.nextAudioStart = now + AUDIO_BUFFER_AHEAD_SECONDS;
  }
  source.start(state.nextAudioStart);
  state.nextAudioStart += audioBuffer.duration;
  source.onended = () => source.disconnect();

  markAudioReceived();
}

function markAudioReceived() {
  const wasReceiving = state.audioReceived;
  state.audioReceived = true;
  if (!wasReceiving) updateAudioState();
}

function updateAudioState() {
  const hasLiveAudio = state.audioReceived
    && state.audioDestination?.stream.getAudioTracks().some((track) => track.readyState === 'live') === true;
  const stateChanged = state.lastAudioLive !== hasLiveAudio;
  state.lastAudioLive = hasLiveAudio;

  if (stateChanged) {
    setTextIfChanged($('#audioBadge'), hasLiveAudio ? 'áudio do PC: recebido' : 'áudio do PC: aguardando');
    if (state.recordingPhase === 'idle') {
      setTextIfChanged(
        $('#recordingMessage'),
        hasLiveAudio
          ? 'Áudio recebido. A gravação usará a câmera e o som do PC.'
          : 'Conecte ao PC para liberar a gravação com áudio.',
      );
    }
  }

  updateRecordingButtons(hasLiveAudio);
}

function updateRecordingButtons(hasLiveAudio = state.audioReceived
  && state.audioDestination?.stream.getAudioTracks().some((track) => track.readyState === 'live') === true) {
  const startButton = $('#startRecording');
  const stopButton = $('#stopRecording');
  if (!startButton || !stopButton) return;

  const isRecording = state.recordingPhase === 'recording';
  const canRecord = hasLiveAudio && !!state.localStream && state.recordingPhase === 'idle';
  const startLocked = !canRecord;
  startButton.disabled = startLocked;
  startButton.classList.toggle('is-locked', startLocked);
  startButton.setAttribute('aria-disabled', String(startLocked));
  startButton.textContent = isRecording
    ? 'Gravando…'
    : state.recordingPhase === 'finishing'
      ? 'Finalizando…'
      : 'Iniciar gravação';

  const stopLocked = !isRecording;
  stopButton.disabled = stopLocked;
  stopButton.classList.toggle('is-locked', stopLocked);
  stopButton.setAttribute('aria-disabled', String(stopLocked));
  stopButton.textContent = 'Parar gravação';

  const switchButton = $('#switchCamera');
  if (switchButton) {
    const switchLocked = !state.localStream || state.recordingPhase !== 'idle';
    switchButton.disabled = switchLocked;
    switchButton.classList.toggle('is-locked', switchLocked);
    switchButton.setAttribute('aria-disabled', String(switchLocked));
  }
}

function startVideoFpsMonitor() {
  stopVideoFpsMonitor();
  const video = $('#localVideo');
  if (!video || typeof video.requestVideoFrameCallback !== 'function') {
    updateCameraInfo();
    return;
  }

  const monitorId = ++state.videoMonitorId;
  let sampleStartedAt = performance.now();
  let sampledFrames = 0;
  let previousPresentedFrames = null;

  const onFrame = (timestamp, metadata) => {
    if (monitorId !== state.videoMonitorId) return;

    const presentedFrames = Number(metadata?.presentedFrames);
    if (Number.isFinite(presentedFrames)) {
      if (previousPresentedFrames !== null) {
        sampledFrames += Math.max(0, presentedFrames - previousPresentedFrames);
      }
      previousPresentedFrames = presentedFrames;
    } else {
      sampledFrames += 1;
    }

    const elapsed = timestamp - sampleStartedAt;
    if (elapsed >= 1000) {
      if (sampledFrames > 0) {
        state.measuredVideoFps = sampledFrames * 1000 / elapsed;
      }
      updateCameraInfo();
      sampleStartedAt = timestamp;
      sampledFrames = 0;
      previousPresentedFrames = Number.isFinite(presentedFrames) ? presentedFrames : null;
    }

    video.requestVideoFrameCallback(onFrame);
  };

  video.requestVideoFrameCallback(onFrame);
}

function stopVideoFpsMonitor() {
  state.videoMonitorId += 1;
  state.measuredVideoFps = null;
}

function cameraSettings() {
  return state.cameraTrack?.getSettings?.() || state.localStream?.getVideoTracks()[0]?.getSettings?.() || {};
}

function currentCameraFps() {
  if (Number.isFinite(state.measuredVideoFps) && state.measuredVideoFps > 0) {
    return state.measuredVideoFps;
  }
  const fps = Number(cameraSettings().frameRate);
  return Number.isFinite(fps) && fps > 0 ? fps : null;
}

function updateCameraInfo() {
  const element = $('#cameraInfo');
  if (!element) return;

  const settings = cameraSettings();
  const fps = currentCameraFps();
  const width = Number(settings.width);
  const height = Number(settings.height);
  if (fps) {
    setTextIfChanged(element, `vídeo: ${Math.round(fps)} quadros/s`);
  } else {
    setTextIfChanged(element, 'câmera: pronta');
  }
  element.classList.toggle('camera-warning', !!fps && fps < MIN_ACCEPTABLE_CAMERA_FPS);
  if (width > 0 && height > 0 && fps) {
    element.title = `${width} × ${height} · ${Math.round(fps)} quadros por segundo`;
  } else {
    element.removeAttribute('title');
  }
}

async function startRecording() {
  if (state.recorder || state.recordingPhase !== 'idle') return;
  const videoTracks = state.localStream?.getVideoTracks() || [];
  const audioTracks = state.audioDestination?.stream.getAudioTracks()
    .filter((track) => track.readyState === 'live') || [];
  if (videoTracks.length === 0 || audioTracks.length === 0 || !state.audioReceived) {
    setStatus('Câmera e áudio do PC são necessários', 'amber');
    return;
  }
  if (!window.MediaRecorder) {
    setStatus('Este navegador não oferece gravação local', 'red');
    $('#recordingMessage').textContent = 'Use um navegador atualizado no celular para gravar câmera e áudio recebido.';
    return;
  }

  const mimeType = chooseRecordingMimeType();
  const options = {
    ...(mimeType ? { mimeType } : {}),
    videoBitsPerSecond: 5_000_000,
    audioBitsPerSecond: 192_000,
  };
  try {
    state.recordingStream = new MediaStream([...videoTracks, ...audioTracks]);
    state.recorder = new MediaRecorder(state.recordingStream, options);
  } catch (error) {
    setStatus('Este navegador não consegue gravar câmera + áudio', 'red');
    $('#recordingMessage').textContent = error?.message || 'MediaRecorder indisponível para este formato.';
    state.recordingStream = null;
    state.recorder = null;
    return;
  }

  state.chunks = [];
  state.recordingError = '';
  const recorder = state.recorder;
  recorder.ondataavailable = (event) => {
    if (event.data?.size) state.chunks.push(event.data);
  };
  recorder.onerror = (event) => {
    state.recordingError = event.error?.message || 'O navegador encontrou um erro ao gravar.';
    setRecordingIndicator('finishing');
    setStatus('Erro durante a gravação', 'red');
  };
  recorder.onstop = finishRecording;

  try {
    recorder.start(1000);
  } catch (error) {
    state.recorder = null;
    state.recordingStream = null;
    setStatus('Não foi possível iniciar a gravação', 'red');
    $('#recordingMessage').textContent = error?.message || 'O navegador recusou o início da gravação.';
    return;
  }

  state.recordingStartedAt = performance.now();
  state.recordingPhase = 'recording';
  state.recordingTimer = window.setInterval(updateRecordingTime, 250);
  updateRecordingButtons();
  $('#recordingMessage').textContent = recordingDescription();
  $('#recordingTime').textContent = '00:00';
  setRecordingIndicator('recording');
  setStatus('Gravando no celular', 'green');
}

function recordingDescription() {
  const fps = currentCameraFps();
  if (fps && fps < MIN_ACCEPTABLE_CAMERA_FPS) {
    return `A câmera está entregando ${Math.round(fps)} quadros/s neste momento.`;
  }
  return 'Gravando câmera + áudio do PC.';
}

function stopRecording() {
  if (!state.recorder || state.recorder.state === 'inactive') return;
  state.recordingPhase = 'finishing';
  setRecordingIndicator('finishing');
  updateRecordingButtons();
  state.recorder.stop();
  setStatus('Finalizando arquivo local', 'amber');
}

function finishRecording() {
  window.clearInterval(state.recordingTimer);
  state.recordingTimer = null;
  const recorder = state.recorder;
  if (!recorder) return;

  const mimeType = recorder.mimeType || 'video/webm';
  const blob = new Blob(state.chunks, { type: mimeType });
  const recordingError = state.recordingError;
  state.recorder = null;
  // Do not stop these tracks: they are the same tracks used by the live
  // preview and by the next recording. MediaRecorder.stop() is sufficient.
  state.recordingStream = null;
  state.recordingStartedAt = 0;
  state.recordingPhase = 'idle';
  setRecordingIndicator('idle');

  if (recordingError || blob.size === 0) {
    updateAudioState();
    $('#recordingMessage').textContent = recordingError || 'O arquivo não recebeu dados de vídeo e áudio.';
    setStatus('Não foi possível finalizar a gravação', 'red');
    return;
  }

  if (state.lastDownloadUrl) URL.revokeObjectURL(state.lastDownloadUrl);
  state.lastDownloadUrl = URL.createObjectURL(blob);
  const extension = mimeType.includes('mp4') ? 'mp4' : 'webm';
  const filename = 'audiolink-' + new Date().toISOString().replace(/[:.]/g, '-') + '.' + extension;
  state.lastRecordedFile = typeof File === 'function' ? new File([blob], filename, { type: mimeType }) : null;
  const link = $('#downloadRecording');
  link.href = state.lastDownloadUrl;
  link.download = filename;
  link.textContent = 'Baixar gravação (' + Math.round(blob.size / 1024) + ' KB)';
  link.hidden = false;

  const shareButton = $('#shareRecording');
  if (shareButton) {
    const canShareFile = Boolean(
      state.lastRecordedFile
      && typeof navigator.share === 'function'
      && (!navigator.canShare || navigator.canShare({ files: [state.lastRecordedFile] })),
    );
    shareButton.hidden = !canShareFile;
  }

  updateAudioState();
  $('#recordingMessage').textContent = 'Arquivo pronto no celular. Baixe ou compartilhe antes de sair desta página.';
  setStatus('Gravação finalizada localmente', 'green');
}

async function shareRecording() {
  if (!state.lastRecordedFile || typeof navigator.share !== 'function') return;
  try {
    await navigator.share({
      title: 'Gravação AudioLink',
      files: [state.lastRecordedFile],
    });
  } catch (error) {
    if (error?.name !== 'AbortError') {
      $('#recordingMessage').textContent = 'Não foi possível abrir o compartilhamento. Use o botão Baixar gravação.';
    }
  }
}

function setRecordingIndicator(mode) {
  const indicator = $('#recordingIndicator');
  const label = $('#recordingIndicatorLabel');
  if (!indicator || !label) return;

  if (mode === 'recording') {
    indicator.hidden = false;
    indicator.classList.remove('is-finishing');
    label.textContent = 'Gravando';
    indicator.setAttribute('aria-label', 'Gravação em andamento');
    return;
  }
  if (mode === 'finishing') {
    indicator.hidden = false;
    indicator.classList.add('is-finishing');
    label.textContent = 'Finalizando';
    indicator.setAttribute('aria-label', 'Finalizando a gravação');
    return;
  }

  indicator.hidden = true;
  indicator.classList.remove('is-finishing');
  indicator.removeAttribute('aria-label');
}

function disableRecording(reason = '') {
  if (reason && state.recorder) {
    state.recordingError = reason;
  }
  if (state.recorder?.state === 'recording') {
    state.recordingPhase = 'finishing';
    setRecordingIndicator('finishing');
    state.recorder.stop();
  }
  if (!state.recorder) {
    state.recordingPhase = 'idle';
    setRecordingIndicator('idle');
  }
  updateRecordingButtons(false);
}

function chooseRecordingMimeType() {
  const candidates = [
    'video/webm;codecs=vp9,opus',
    'video/webm;codecs=vp8,opus',
    'video/mp4;codecs=avc1.42E01E,mp4a.40.2',
    'video/mp4',
    'video/webm',
  ];
  return candidates.find((candidate) => MediaRecorder.isTypeSupported?.(candidate)) || '';
}

function updateRecordingTime() {
  if (!state.recordingStartedAt) return;
  const seconds = Math.floor((performance.now() - state.recordingStartedAt) / 1000);
  const minutes = String(Math.floor(seconds / 60)).padStart(2, '0');
  const remainder = String(seconds % 60).padStart(2, '0');
  $('#recordingTime').textContent = minutes + ':' + remainder;
}

function clearAudioQueue() {
  state.pendingPackets = [];
  state.audioQueue = [];
  state.audioQueueFrames = 0;
}

function closeAudioGraph() {
  clearAudioQueue();
  disconnectAudioWorklet();
  state.audioFormat = null;
  state.audioReceived = false;
  state.lastAudioLive = null;
  const context = state.audioContext;
  state.audioContext = null;
  state.audioDestination = null;
  state.audioWorkletModuleLoaded = false;
  if (context) context.close().catch(() => {});
}

function closePhoneSession() {
  if (state.recorder?.state === 'recording') {
    state.recordingError = 'A página foi fechada durante a gravação.';
    state.recorder.stop();
  }
  releaseWakeLock();
  stopVideoFpsMonitor();
  state.socket?.close();
  state.localStream?.getTracks().forEach((track) => track.stop());
  closeAudioGraph();
}
