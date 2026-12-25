import assert from 'node:assert/strict';
import test from 'node:test';

import {
  applyGain,
  dbfs,
  meterPercent,
  mixChannels,
  peakOf,
} from '../demo/dsp.mjs';

function assertCloseArray(actual, expected, epsilon = 1e-6) {
  assert.equal(actual.length, expected.length);
  actual.forEach((value, index) => {
    assert.ok(Math.abs(value - expected[index]) <= epsilon, `índice ${index}: ${value} ≠ ${expected[index]}`);
  });
}

test('mede pico e dBFS com silêncio explícito', () => {
  assert.equal(peakOf(new Float32Array([0, 0, 0])), 0);
  assert.equal(dbfs(0), Number.NEGATIVE_INFINITY);
  assert.equal(meterPercent(Number.NEGATIVE_INFINITY), 0);
  assert.equal(Math.round(dbfs(0.5) * 100) / 100, -6.02);
});

test('aplica ganho 0, 0.5 e 1 sem alterar o buffer de entrada', () => {
  const input = new Float32Array([0.2, -0.4, 0.8]);

  assertCloseArray([...applyGain(input, 0)], [0, 0, 0]);
  assertCloseArray([...applyGain(input, 0.5)], [0.1, -0.2, 0.4]);
  assertCloseArray([...applyGain(input, 1)], [0.2, -0.4, 0.8]);
  assertCloseArray([...input], [0.2, -0.4, 0.8]);
});

test('mute silencia somente o canal solicitado', () => {
  const result = mixChannels([
    { samples: new Float32Array([0.5, 0.5]), gain: 1, muted: true },
    { samples: new Float32Array([0.25, -0.25]), gain: 1, muted: false },
  ]);

  assertCloseArray([...result.output], [0.25, -0.25]);
  assertCloseArray(result.prePeaks, [0.5, 0.25]);
  assertCloseArray(result.postPeaks, [0, 0.25]);
});

test('soma fontes diferentes e preserva medição pré e pós-fader', () => {
  const result = mixChannels([
    { samples: new Float32Array([0.8, 0.2]), gain: 0.5, muted: false },
    { samples: new Float32Array([0.1, 0.4]), gain: 1, muted: false },
  ]);

  assertCloseArray([...result.output], [0.5, 0.5]);
  assertCloseArray(result.prePeaks, [0.8, 0.4]);
  assertCloseArray(result.postPeaks, [0.4, 0.4]);
  assert.equal(result.clippedSamples, 0);
});

test('master e proteção não permitem wraparound nem NaN', () => {
  const result = mixChannels([
    { samples: new Float32Array([0.9, -0.9]), gain: 1, muted: false },
    { samples: new Float32Array([0.8, -0.8]), gain: 1, muted: false },
  ], 1);

  assertCloseArray([...result.output], [1, -1]);
  assert.ok(Math.abs(result.masterPrePeak - 1.7) <= 1e-6);
  assert.ok(Math.abs(result.masterPostPeak - 1) <= 1e-6);
  assert.equal(result.clippedSamples, 2);
  assert.ok([...result.output].every(Number.isFinite));
});
