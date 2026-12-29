class AudioLinkPcmProcessor extends AudioWorkletProcessor {
  constructor(options) {
    super();
    const configuredChannels = Number(options?.processorOptions?.channels);
    const configuredInputRate = Number(options?.processorOptions?.inputSampleRate);
    this.channels = Math.min(2, Math.max(1, Number.isFinite(configuredChannels) ? configuredChannels : 2));
    this.inputSampleRate = Number.isFinite(configuredInputRate) && configuredInputRate > 0
      ? configuredInputRate
      : sampleRate;
    this.resampleRatio = this.inputSampleRate / sampleRate;
    this.capacity = Math.max(2048, Math.ceil(this.inputSampleRate * 0.25));
    this.buffers = Array.from({ length: this.channels }, () => new Float32Array(this.capacity));
    this.readIndex = 0;
    this.writeIndex = 0;
    this.availableFrames = 0;
    this.fractionalPosition = 0;
    this.port.onmessage = (event) => this.enqueue(event.data);
  }

  enqueue(data) {
    const inputBuffer = data instanceof ArrayBuffer ? data : data?.buffer;
    if (!(inputBuffer instanceof ArrayBuffer)) return;

    const samples = new Float32Array(inputBuffer);
    const frameCount = Math.floor(samples.length / this.channels);
    for (let frame = 0; frame < frameCount; frame += 1) {
      if (this.availableFrames >= this.capacity) {
        this.readIndex = (this.readIndex + 1) % this.capacity;
        this.availableFrames -= 1;
      }

      for (let channel = 0; channel < this.channels; channel += 1) {
        this.buffers[channel][this.writeIndex] = samples[frame * this.channels + channel];
      }
      this.writeIndex = (this.writeIndex + 1) % this.capacity;
      this.availableFrames += 1;
    }
  }

  process(_inputs, outputs) {
    const output = outputs[0];
    const frameCount = output?.[0]?.length || 128;

    if (Math.abs(this.resampleRatio - 1) < 1e-6) {
      for (let frame = 0; frame < frameCount; frame += 1) {
        const hasSample = this.availableFrames > 0;
        for (let channel = 0; channel < output.length; channel += 1) {
          const sourceChannel = Math.min(channel, this.channels - 1);
          output[channel][frame] = hasSample ? this.buffers[sourceChannel][this.readIndex] : 0;
        }

        if (hasSample) {
          this.readIndex = (this.readIndex + 1) % this.capacity;
          this.availableFrames -= 1;
        }
      }
      return true;
    }

    for (let frame = 0; frame < frameCount; frame += 1) {
      if (this.availableFrames < 2) {
        for (let channel = 0; channel < output.length; channel += 1) {
          output[channel][frame] = 0;
        }
        continue;
      }

      const index0 = this.readIndex;
      const index1 = (this.readIndex + 1) % this.capacity;
      const frac = this.fractionalPosition;
      for (let channel = 0; channel < output.length; channel += 1) {
        const sourceChannel = Math.min(channel, this.channels - 1);
        const s0 = this.buffers[sourceChannel][index0];
        const s1 = this.buffers[sourceChannel][index1];
        output[channel][frame] = s0 + (s1 - s0) * frac;
      }

      this.fractionalPosition += this.resampleRatio;
      const advance = Math.floor(this.fractionalPosition);
      if (advance > 0) {
        const step = Math.min(advance, this.availableFrames);
        this.readIndex = (this.readIndex + step) % this.capacity;
        this.availableFrames -= step;
        this.fractionalPosition -= advance;
      }
    }

    return true;
  }
}

registerProcessor('audiolink-pcm-output', AudioLinkPcmProcessor);
