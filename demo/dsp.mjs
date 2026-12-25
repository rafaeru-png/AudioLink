export const MIN_DBFS = -60;

export function clamp(value, min, max) {
  return Math.min(max, Math.max(min, value));
}

export function peakOf(samples) {
  let peak = 0;

  for (const sample of samples) {
    if (!Number.isFinite(sample)) {
      continue;
    }

    peak = Math.max(peak, Math.abs(sample));
  }

  return peak;
}

export function dbfs(peak) {
  if (!Number.isFinite(peak) || peak <= Number.EPSILON) {
    return Number.NEGATIVE_INFINITY;
  }

  return 20 * Math.log10(peak);
}

export function meterPercent(db) {
  if (!Number.isFinite(db)) {
    return 0;
  }

  return clamp(((db - MIN_DBFS) / (0 - MIN_DBFS)) * 100, 0, 100);
}

export function applyGain(samples, gain, muted = false) {
  const output = new Float32Array(samples.length);
  const effectiveGain = muted ? 0 : clamp(gain, 0, 1.5);

  for (let index = 0; index < samples.length; index += 1) {
    const sample = Number.isFinite(samples[index]) ? samples[index] : 0;
    output[index] = sample * effectiveGain;
  }

  return output;
}

/**
 * Deterministic PCM mixer used by the test harness.
 *
 * The product policy is deliberately explicit: sources are measured before
 * their fader, gain is applied per channel, all channels are summed, and the
 * final safety stage clamps to [-1, 1] while reporting how many samples were
 * clipped. There is no hidden normalization or fake meter value.
 */
export function mixChannels(channels, masterGain = 1) {
  const length = channels.reduce(
    (largest, channel) => Math.max(largest, channel.samples.length),
    0,
  );
  const mixed = new Float32Array(length);
  const prePeaks = [];
  const postPeaks = [];
  const safeMasterGain = clamp(masterGain, 0, 1.5);

  for (const channel of channels) {
    const pre = peakOf(channel.samples);
    const processed = applyGain(channel.samples, channel.gain, channel.muted);
    const post = peakOf(processed);

    prePeaks.push(pre);
    postPeaks.push(post);

    for (let index = 0; index < processed.length; index += 1) {
      mixed[index] += processed[index];
    }
  }

  const output = new Float32Array(length);
  let masterPrePeak = 0;
  let masterPostPeak = 0;
  let clippedSamples = 0;

  for (let index = 0; index < mixed.length; index += 1) {
    const raw = mixed[index] * safeMasterGain;
    const finiteRaw = Number.isFinite(raw) ? raw : 0;
    const absoluteRaw = Math.abs(finiteRaw);
    masterPrePeak = Math.max(masterPrePeak, absoluteRaw);

    if (absoluteRaw > 1) {
      clippedSamples += 1;
    }

    const safe = clamp(finiteRaw, -1, 1);
    output[index] = safe;
    masterPostPeak = Math.max(masterPostPeak, Math.abs(safe));
  }

  return {
    output,
    prePeaks,
    postPeaks,
    masterPrePeak,
    masterPostPeak,
    clippedSamples,
  };
}
