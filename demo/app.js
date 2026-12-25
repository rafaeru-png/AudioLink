import { dbfs, meterPercent } from './dsp.mjs';

const $ = (selector) => document.querySelector(selector);

const state = {
  captureMode: 'computer',
  modeChoicePending: false,
  audioContext: null,
  masterInput: null,
  masterPre: null,
  limiter: null,
  masterGainNode: null,
  masterPost: null,
  monitorGain: null,
  transportDestination: null,
  nativeAudio: null,
  running: false,
  monitor: false,
  animationFrame: null,
  signalingSocket: null,
  peerConnection: null,
  pendingTransportIce: [],
  transportSession: null,
  transportStatsTimer: null,
};

function setStatus(message, tone = 'amber') {
  const status = $('#sessionStatus');
  if (!status) return;
  const dot = document.createElement('span');
  dot.className = `status-dot ${['amber', 'blue', 'green', 'red'].includes(tone) ? tone : 'amber'}`;
  status.replaceChildren(dot, document.createTextNode(String(message)));
}

function setInfo(message) {
  const target = $('#catalogMessage');
  if (target) target.textContent = message;
}

function renderMode() {
  const computer = state.captureMode === 'computer';
  $('#modeComputer')?.classList.toggle('selected', computer);
  $('#modeComputerMic')?.classList.toggle('selected', !computer);
  $('#modeDescription').textContent = computer
    ? 'Somente o som do computador será enviado.'
    : 'O som do computador e a entrada escolhida serão enviados juntos.';
}

function setCaptureMode(mode) {
  if (mode !== 'computer' && mode !== 'computer-mic') return;
  state.captureMode = mode;
  state.modeChoicePending = true;
  renderMode();
  sendNativeCaptureMode();
  setInfo(mode === 'computer'
    ? 'A gravação usará somente o som do computador.'
    : 'A gravação também usará o microfone ou a interface escolhida no computador.');
}

function formatLevel(peak) {
  return peak <= 0.00001 ? 'Aguardando áudio' : peak >= 0.95 ? 'Nível alto' : 'Áudio recebido';
}

function setupAudioGraph(sampleRate) {
  const AudioContextClass = window.AudioContext || window.webkitAudioContext;
  if (!AudioContextClass) {
    throw new Error('Este navegador não consegue reproduzir áudio.');
  }

  state.audioContext = new AudioContextClass({ sampleRate });
  state.masterInput = state.audioContext.createGain();
  state.masterPre = state.audioContext.createAnalyser();
  state.masterPre.fftSize = 2048;
  state.limiter = state.audioContext.createDynamicsCompressor();
  state.limiter.threshold.value = -1;
  state.limiter.knee.value = 0;
  state.limiter.ratio.value = 20;
  state.limiter.attack.value = 0.003;
  state.limiter.release.value = 0.12;
  state.masterGainNode = state.audioContext.createGain();
  state.masterPost = state.audioContext.createAnalyser();
  state.masterPost.fftSize = 2048;
  state.monitorGain = state.audioContext.createGain();
  state.monitorGain.gain.value = 0;
  state.transportDestination = state.audioContext.createMediaStreamDestination();

  state.masterInput.connect(state.masterPre);
  state.masterPre.connect(state.limiter);
  state.limiter.connect(state.masterGainNode);
  state.masterGainNode.connect(state.masterPost);
  state.masterGainNode.connect(state.transportDestination);
  state.masterPost.connect(state.monitorGain);
  state.monitorGain.connect(state.audioContext.destination);
  configureMaster();
}

async function loadTransportSession() {
  const response = await fetch('./api/session', { cache: 'no-store' });
  if (!response.ok) throw new Error('Não foi possível preparar a conexão local.');
  state.transportSession = await response.json();
  $('#pairingCode').textContent = state.transportSession.pairingCode || 'indisponível';
  const phoneUrl = state.transportSession.phoneUrls?.[0]
    || (location.origin + state.transportSession.phonePath);
  const lanAvailable = state.transportSession.lanAvailable !== false
    && Array.isArray(state.transportSession.phoneUrls)
    && state.transportSession.phoneUrls.length > 0;
  $('#phoneUrl').textContent = lanAvailable
    ? phoneUrl
    : 'Use o servidor HTTPS do AudioLink para conectar o celular.';
  $('#phoneUrl').title = lanAvailable ? phoneUrl : '';
  $('#copyPhoneUrl').disabled = !lanAvailable;
  $('#enableTransport').disabled = !lanAvailable || state.transportSession.secureContextRequiredForCamera;
  $('#transportHint').textContent = !lanAvailable
    ? 'Esta página está disponível somente neste PC. Inicie o servidor HTTPS com acesso à rede para usar o celular.'
    : state.transportSession.secureContextRequiredForCamera
      ? 'Para usar a câmera, o servidor precisa estar aberto com conexão segura.'
      : 'Abra o link no celular e permita o uso da câmera.';
}

async function requestNativeSystemAudio() {
  if (!state.transportSession) await loadTransportSession();
  if (state.nativeAudio?.node) return state.nativeAudio.node;
  if (state.nativeAudio?.ready) return state.nativeAudio.ready;

  const scheme = location.protocol === 'https:' ? 'wss' : 'ws';
  const socketUrl = `${scheme}://${location.host}/native-audio?role=browser&code=${encodeURIComponent(state.transportSession.pairingCode)}`;
  const runtime = {
    socket: new WebSocket(socketUrl),
    queue: [],
    readOffset: 0,
    node: null,
    ready: null,
    connectedToGraph: false,
    sampleRate: 0,
    channels: 0,
  };
  runtime.socket.binaryType = 'arraybuffer';
  state.nativeAudio = runtime;

  runtime.ready = new Promise((resolve, reject) => {
    let settled = false;
    const timeout = setTimeout(() => fail(new Error('O AudioLink no computador ainda não foi iniciado.')), 30000);
    const fail = (error) => {
      if (settled) return;
      settled = true;
      clearTimeout(timeout);
      reject(error);
    };

    runtime.socket.addEventListener('open', () => {
      setInfo('Conexão com o AudioLink do computador pronta; aguardando o áudio.');
      sendNativeCaptureMode();
    }, { once: true });
    runtime.socket.addEventListener('error', () => fail(new Error('Não foi possível conectar ao AudioLink no computador.')));
    runtime.socket.addEventListener('close', () => {
      if (!runtime.node) fail(new Error('O AudioLink no computador foi fechado.'));
      if (state.running) {
        setStatus('Áudio desconectado', 'amber');
        setInfo('Abra novamente o AudioLink no computador para retomar o áudio.');
      }
    });
    runtime.socket.addEventListener('message', async (event) => {
      if (typeof event.data === 'string') {
        let message;
        try { message = JSON.parse(event.data); } catch { return; }

        if (message.type === 'waiting-for-native') {
          setInfo('A página está pronta. Clique em “Iniciar áudio” na janela AudioLink do computador.');
          return;
        }
        if (message.type === 'native-ended') {
          setInfo('O áudio do computador foi encerrado.');
          return;
        }
        if (message.type === 'capture-mode') {
          if (!state.modeChoicePending || message.mode === state.captureMode) {
            state.captureMode = message.mode === 'computer-mic' ? 'computer-mic' : 'computer';
            state.modeChoicePending = false;
            renderMode();
          }
          return;
        }
        if (message.type !== 'format') return;

        if (message.encoding !== 'float32le'
          || !Number.isInteger(message.sampleRate)
          || !Number.isInteger(message.channels)
          || message.sampleRate <= 0
          || message.channels <= 0) {
          fail(new Error('O formato de áudio recebido não é válido.'));
          return;
        }

        runtime.sampleRate = message.sampleRate;
        runtime.channels = message.channels;
        try {
          if (!state.audioContext) setupAudioGraph(message.sampleRate);
          if (state.audioContext.sampleRate !== message.sampleRate) {
            fail(new Error('O computador e o navegador estão usando qualidades de áudio diferentes.'));
            return;
          }
          runtime.node = createNativePcmNode(state.audioContext, runtime);
          clearTimeout(timeout);
          settled = true;
          resolve(runtime.node);
        } catch (error) {
          fail(error);
        }
        return;
      }

      const arrayBuffer = event.data instanceof ArrayBuffer
        ? event.data
        : await event.data.arrayBuffer();
      if (arrayBuffer.byteLength % Float32Array.BYTES_PER_ELEMENT !== 0) return;
      if (runtime.queue.length >= 24) runtime.queue.shift();
      runtime.queue.push(new Float32Array(arrayBuffer));
    });
  });

  return runtime.ready;
}

function createNativePcmNode(context, runtime) {
  const outputChannels = Math.max(1, Math.min(runtime.channels, 2));
  const processor = context.createScriptProcessor(1024, 0, outputChannels);
  processor.onaudioprocess = (event) => {
    const output = event.outputBuffer;
    for (let channel = 0; channel < output.numberOfChannels; channel++) {
      output.getChannelData(channel).fill(0);
    }

    let outputFrame = 0;
    while (outputFrame < output.length) {
      const chunk = runtime.queue[0];
      if (!chunk) break;
      const availableFrames = (chunk.length / runtime.channels) - runtime.readOffset;
      const framesToCopy = Math.min(output.length - outputFrame, availableFrames);
      for (let frame = 0; frame < framesToCopy; frame++) {
        const sourceFrame = runtime.readOffset + frame;
        for (let channel = 0; channel < output.numberOfChannels; channel++) {
          const sourceChannel = Math.min(channel, runtime.channels - 1);
          output.getChannelData(channel)[outputFrame + frame] = chunk[sourceFrame * runtime.channels + sourceChannel] || 0;
        }
      }
      runtime.readOffset += framesToCopy;
      outputFrame += framesToCopy;
      if (runtime.readOffset >= chunk.length / runtime.channels) {
        runtime.queue.shift();
        runtime.readOffset = 0;
      }
    }
  };
  return processor;
}

function sendNativeCaptureMode() {
  const runtime = state.nativeAudio;
  if (!runtime?.socket || runtime.socket.readyState !== WebSocket.OPEN) return;
  runtime.socket.send(JSON.stringify({ type: 'capture-mode', mode: state.captureMode }));
}

function stopNativeSystemAudio() {
  const runtime = state.nativeAudio;
  if (!runtime) return;
  try { runtime.node?.disconnect(); } catch { /* fechamento idempotente */ }
  try { runtime.socket?.close(); } catch { /* fechamento idempotente */ }
  state.nativeAudio = null;
}

async function startAudio() {
  if (state.running) return true;

  try {
    await loadTransportSession();
    const nativeNode = await requestNativeSystemAudio();
    await state.audioContext.resume();
    if (!state.nativeAudio.connectedToGraph) {
      nativeNode.connect(state.masterInput);
      state.nativeAudio.connectedToGraph = true;
    }
    state.running = true;
    $('#startAudio').textContent = 'Parar áudio';
    $('#startAudio').classList.remove('primary');
    $('#startAudio').classList.add('secondary');
    setStatus('Áudio ativo', 'green');
    setInfo('O áudio está chegando do computador.');
    $('#audioBadge').textContent = 'ativo';
    $('#audioBadge').classList.add('active');
    tick();
    return true;
  } catch (error) {
    setStatus('Áudio não iniciou', 'red');
    setInfo(error.message || 'Não foi possível iniciar o áudio.');
    stopNativeSystemAudio();
    return false;
  }
}

async function stopAudio() {
  state.running = false;
  if (state.animationFrame) cancelAnimationFrame(state.animationFrame);
  stopNativeSystemAudio();
  if (state.signalingSocket) state.signalingSocket.close();
  if (state.audioContext) await state.audioContext.close().catch(() => {});
  state.audioContext = null;
  state.transportDestination = null;
  state.masterInput = null;
  state.peerConnection = null;
  $('#startAudio').textContent = 'Iniciar áudio';
  $('#startAudio').classList.add('primary');
  $('#startAudio').classList.remove('secondary');
  $('#audioBadge').textContent = 'parado';
  $('#audioBadge').classList.remove('active');
  setStatus('Pronto para começar', 'amber');
  setInfo('O áudio está parado.');
}

function setTransportStatus(message, tone = 'amber') {
  const target = $('#transportStatus');
  if (!target) return;
  const dot = document.createElement('span');
  dot.className = `status-dot ${['amber', 'blue', 'green', 'red'].includes(tone) ? tone : 'amber'}`;
  const content = document.createElement('div');
  const title = document.createElement('strong');
  title.textContent = String(message);
  const detail = document.createElement('small');
  detail.textContent = 'Áudio do computador para o celular';
  content.append(title, detail);
  target.replaceChildren(dot, content);
}

async function enableTransport() {
  try {
    if (!state.running && !(await startAudio())) return;
    if (!state.transportDestination) throw new Error('Inicie o áudio antes de conectar o celular.');
    if (!state.transportSession) await loadTransportSession();
    if (state.signalingSocket?.readyState === WebSocket.OPEN) return;

    const scheme = location.protocol === 'https:' ? 'wss' : 'ws';
    const socketUrl = `${scheme}://${location.host}/signal?role=pc&code=${encodeURIComponent(state.transportSession.pairingCode)}`;
    const socket = new WebSocket(socketUrl);
    state.signalingSocket = socket;
    $('#enableTransport').disabled = true;
    setTransportStatus('Aguardando o celular', 'amber');

    socket.onopen = () => {
      setTransportStatus('Pronto para o celular', 'blue');
      $('#transportHint').textContent = 'Abra o link no celular e autorize a câmera.';
    };
    socket.onmessage = (event) => {
      try {
        handleTransportMessage(JSON.parse(event.data)).catch((error) => {
          setTransportStatus('Não foi possível conectar', 'amber');
          $('#transportHint').textContent = error.message;
        });
      } catch {
        setTransportStatus('Resposta inválida', 'amber');
      }
    };
    socket.onerror = () => {
      setTransportStatus('Servidor local indisponível', 'amber');
      $('#enableTransport').disabled = false;
    };
    socket.onclose = () => {
      if (state.signalingSocket !== socket) return;
      state.signalingSocket = null;
      state.peerConnection?.close();
      state.peerConnection = null;
      $('#enableTransport').disabled = false;
      setTransportStatus('Celular desconectado', 'amber');
      $('#transportStats').textContent = 'Ainda não há um celular conectado.';
    };
  } catch (error) {
    setTransportStatus('Não foi possível conectar', 'amber');
    $('#transportHint').textContent = error.message;
    $('#enableTransport').disabled = false;
  }
}

function ensureTransportPeer() {
  if (state.peerConnection) return state.peerConnection;
  const peer = new RTCPeerConnection({ iceServers: [] });
  state.peerConnection = peer;
  const stream = state.transportDestination.stream;
  for (const track of stream.getTracks()) peer.addTrack(track, stream);
  peer.onicecandidate = (event) => {
    if (event.candidate) sendTransportSignal('ice', event.candidate.toJSON ? event.candidate.toJSON() : event.candidate);
  };
  peer.onconnectionstatechange = () => {
    if (peer.connectionState === 'connected') {
      setTransportStatus('Celular conectado', 'green');
      $('#transportHint').textContent = 'O áudio está sendo enviado. O celular controla a gravação.';
    } else if (['failed', 'disconnected', 'closed'].includes(peer.connectionState)) {
      setTransportStatus('Conexão perdida', 'amber');
    }
  };
  state.transportStatsTimer = window.setInterval(updateTransportStats, 1000);
  return peer;
}

async function handleTransportMessage(message) {
  if (message.type === 'ready') {
    setTransportStatus('Pronto para o celular', 'blue');
    return;
  }
  if (message.type === 'peer-available') {
    setTransportStatus('Celular encontrado', 'amber');
    return;
  }
  if (message.type === 'peer-left') {
    setTransportStatus('Celular desconectado', 'amber');
    return;
  }
  if (message.type === 'control') {
    if (message.action === 'recording-start') {
      $('#transportHint').textContent = 'O celular começou a gravar com o áudio recebido.';
      sendTransportControl('recording-ack');
    } else if (message.action === 'recording-stop') {
      $('#transportHint').textContent = 'O celular está finalizando a gravação.';
      sendTransportControl('recording-ack');
    }
    return;
  }
  if (message.type !== 'signal') return;

  const peer = ensureTransportPeer();
  if (message.kind === 'offer') {
    await peer.setRemoteDescription(message.payload);
    await flushTransportIce();
    const answer = await peer.createAnswer();
    await peer.setLocalDescription(answer);
    sendTransportSignal('answer', peer.localDescription);
  } else if (message.kind === 'ice') {
    if (peer.remoteDescription) await peer.addIceCandidate(message.payload);
    else state.pendingTransportIce.push(message.payload);
  }
}

async function flushTransportIce() {
  while (state.pendingTransportIce.length > 0) {
    await state.peerConnection.addIceCandidate(state.pendingTransportIce.shift());
  }
}

function sendTransportSignal(kind, payload) {
  if (state.signalingSocket?.readyState !== WebSocket.OPEN) return;
  state.signalingSocket.send(JSON.stringify({ type: 'signal', kind, payload }));
}

function sendTransportControl(action) {
  if (state.signalingSocket?.readyState !== WebSocket.OPEN) return;
  state.signalingSocket.send(JSON.stringify({ type: 'control', action, at: performance.now() }));
}

async function updateTransportStats() {
  if (!state.peerConnection) return;
  const reports = await state.peerConnection.getStats();
  let delayMs = null;
  let packetsSent = null;
  for (const report of reports.values()) {
    if (report.type === 'candidate-pair' && report.state === 'succeeded' && Number.isFinite(report.currentRoundTripTime)) {
      delayMs = Math.round(report.currentRoundTripTime * 1000);
    }
    if (report.type === 'outbound-rtp' && report.kind === 'audio') packetsSent = report.packetsSent;
  }
  const delayText = delayMs === null ? 'atraso aguardando' : `atraso ${delayMs} ms`;
  const packetsText = packetsSent === null ? 'áudio aguardando' : `${packetsSent} partes enviadas`;
  $('#transportStats').textContent = `Conexão local · ${delayText} · ${packetsText}`;
}

function readAnalyserPeak(analyser) {
  if (!analyser) return 0;
  const buffer = new Float32Array(analyser.fftSize);
  analyser.getFloatTimeDomainData(buffer);
  let peak = 0;
  for (const sample of buffer) peak = Math.max(peak, Math.abs(sample));
  return peak;
}

function updateMeter(peak) {
  const db = dbfs(peak);
  const fill = $('#masterMeterFill');
  fill.style.width = `${meterPercent(db)}%`;
  fill.style.background = db >= -3 ? 'linear-gradient(90deg, #2fd276 0 55%, #d9df45 72%, #ff5b63 100%)' : '';
  $('#masterLevel').textContent = formatLevel(peak);
  $('#masterDb').textContent = peak <= 0.00001 ? 'sem sinal' : 'sinal recebido';
}

function tick() {
  if (!state.running) return;
  const peak = readAnalyserPeak(state.masterPost);
  updateMeter(peak);
  state.animationFrame = window.requestAnimationFrame(tick);
}

function configureMaster() {
  const value = Number($('#masterSlider').value);
  $('#masterValue').textContent = `${value}%`;
  if (state.masterGainNode && state.audioContext) {
    state.masterGainNode.gain.setTargetAtTime(value / 100, state.audioContext.currentTime, 0.012);
  }
}

function toggleMonitor() {
  state.monitor = !state.monitor;
  if (state.monitorGain && state.audioContext) {
    state.monitorGain.gain.setTargetAtTime(state.monitor ? 0.35 : 0, state.audioContext.currentTime, 0.02);
  }
  $('#monitorButton').classList.toggle('active', state.monitor);
  $('#monitorValue').textContent = state.monitor ? 'ligado' : 'desligado';
}

function configureNavigation() {
  const navigate = (target) => {
    document.querySelectorAll('.nav-item').forEach((item) => item.classList.toggle('active', item.dataset.view === target));
    document.querySelectorAll('.view').forEach((view) => view.classList.toggle('active', view.id === `view-${target}`));
  };
  document.querySelectorAll('[data-view]').forEach((button) => button.addEventListener('click', () => navigate(button.dataset.view)));
  document.querySelectorAll('[data-view-jump]').forEach((button) => button.addEventListener('click', () => navigate(button.dataset.viewJump)));
}

$('#startAudio').addEventListener('click', () => {
  if (state.running) stopAudio();
  else startAudio();
});
$('#modeComputer').addEventListener('click', () => setCaptureMode('computer'));
$('#modeComputerMic').addEventListener('click', () => setCaptureMode('computer-mic'));
$('#enableTransport').addEventListener('click', enableTransport);
$('#copyPhoneUrl').addEventListener('click', async () => {
  const phoneUrl = $('#phoneUrl').textContent;
  if (!phoneUrl || !phoneUrl.startsWith('http')) return;
  try {
    await navigator.clipboard.writeText(phoneUrl);
    $('#transportHint').textContent = 'Link copiado. Abra-o no celular na mesma rede.';
  } catch {
    $('#transportHint').textContent = phoneUrl;
  }
});
$('#masterSlider').addEventListener('input', configureMaster);
$('#monitorButton').addEventListener('click', toggleMonitor);

configureNavigation();
renderMode();
loadTransportSession().catch(() => {
  $('#pairingCode').textContent = 'indisponível';
  $('#phoneUrl').textContent = 'inicie o AudioLink local';
});
