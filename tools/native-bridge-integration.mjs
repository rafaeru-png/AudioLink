import { spawn } from 'node:child_process';

const socket = new WebSocket('ws://127.0.0.1:4181/native-audio?role=browser&code=123456');
let gotFormat = false;
let gotBinary = false;
let output = '';
const probe = 'D:\\Codex\\AudioLink_Codex\\.tools\\dotnet\\dotnet.exe';
const args = [
  'run',
  '--project',
  '.\\tools\\AudioLink.CaptureProbe\\AudioLink.CaptureProbe.csproj',
  '--no-restore',
  '--',
  '--tone',
  '--bridge',
  'http://127.0.0.1:4181/',
];

const timeout = setTimeout(() => {
  socket.close();
  console.error('native bridge integration timeout');
  process.exitCode = 2;
}, 15000);

socket.addEventListener('open', () => {
  const child = spawn(probe, args, { cwd: 'D:\\Codex\\AudioLink_Codex', windowsHide: true });
  child.stdout.on('data', (chunk) => { output += chunk.toString(); });
  child.stderr.on('data', (chunk) => { output += chunk.toString(); });
  child.on('close', (code) => {
    if (code !== 0) {
      console.error(output);
      process.exitCode = code || 2;
    }
  });
});

socket.addEventListener('message', async (event) => {
  if (typeof event.data === 'string') {
    if (event.data.includes('"type":"format"')) gotFormat = true;
  } else {
    gotBinary = true;
  }

  if (gotFormat && gotBinary) {
    clearTimeout(timeout);
    socket.close();
    console.log('native-bridge-integration=ok');
    console.log(output.trim());
  }
});
