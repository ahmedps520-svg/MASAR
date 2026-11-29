using UnityEngine;

namespace Masar.Game
{
    /// <summary>
    /// Synthesised rain sound (M4-1), no recordings:
    /// - outside: a steady wash (noise, band-limited to where rain sits, 400 Hz to 7 kHz, with a slow
    ///   swell) plus single nearby drops as short bright ticks;
    /// - in the cockpit cameras: drops drumming on the roof (lower, louder knocks) over a muffled wash;
    /// - under a roof (tunnel, flyover): fades to a distant wash.
    /// Rendered on the audio thread; inputs are plain fields written by the main thread.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public sealed class WeatherSound : MonoBehaviour
    {
        public bool Raining;
        public bool Interior;
        public bool Covered;
        public float Volume = 0.8f;

        int _sr;
        uint _rng = 911u;
        float _level, _interior, _cover, _vol;
        float _lp1, _lp2, _hp, _hpIn, _swell, _swellT;
        float _tick, _tickEnv, _tickFreq, _tickPhase, _knock, _knockEnv, _knockFreq, _knockPhase, _muff1, _muff2;

        void Awake()
        {
            _sr = AudioSettings.outputSampleRate;
            var src = GetComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = true;
            src.spatialBlend = 0f;
            src.dopplerLevel = 0f;
            src.priority = 10;
            src.clip = AudioClip.Create("MASAR silence", 1024, 1, _sr, false);
            src.Play();
        }

        float Noise() { _rng ^= _rng << 13; _rng ^= _rng >> 17; _rng ^= _rng << 5; return (_rng & 0xFFFFFF) / 8388608f - 1f; }
        float Rand01() => (Noise() + 1f) * 0.5f;

        void OnAudioFilterRead(float[] data, int channels)
        {
            if (_sr <= 0) return;
            int frames = data.Length / Mathf.Max(1, channels);
            float k = 1f - Mathf.Exp(-1f / (0.4f * _sr));          // ~0.4 s fades
            float lpK = 1f - Mathf.Exp(-2f * Mathf.PI * 7000f / _sr);
            float hpK = Mathf.Exp(-2f * Mathf.PI * 400f / _sr);
            float muffK = 1f - Mathf.Exp(-2f * Mathf.PI * 900f / _sr);
            float tickDecay = Mathf.Exp(-1f / (0.004f * _sr)), knockDecay = Mathf.Exp(-1f / (0.012f * _sr));
            float tickChance = 70f / _sr, knockChance = 28f / _sr;
            for (int f = 0; f < frames; f++)
            {
                _level += ((Raining ? 1f : 0f) - _level) * k;
                _interior += ((Interior ? 1f : 0f) - _interior) * k;
                _cover += ((Covered ? 1f : 0f) - _cover) * k;
                _vol += (Mathf.Clamp01(Volume) - _vol) * k;
                float o = 0f;
                if (_level > 0.001f)
                {
                    // wash: white noise, low-passed twice at 7 kHz and high-passed at 400 Hz, with a slow swell
                    float n = Noise();
                    _lp1 += (n - _lp1) * lpK; _lp2 += (_lp1 - _lp2) * lpK;
                    _hp = hpK * (_hp + _lp2 - _hpIn); _hpIn = _lp2;
                    _swellT += 1f / _sr;
                    if (_swellT > 0.05f) { _swellT = 0f; _swell += (Rand01() - _swell) * 0.08f; }
                    float wash = _hp * (0.75f + 0.5f * _swell);
                    // nearby drops: bright ticks
                    if (Rand01() < tickChance) { _tickEnv = 0.4f + 0.6f * Rand01(); _tickFreq = 2500f + 4000f * Rand01(); }
                    _tickPhase += _tickFreq / _sr; if (_tickPhase > 1f) _tickPhase -= 1f;
                    _tick = Mathf.Sin(_tickPhase * 2f * Mathf.PI) * _tickEnv; _tickEnv *= tickDecay;
                    // roof: lower knocks
                    if (Rand01() < knockChance) { _knockEnv = 0.5f + 0.5f * Rand01(); _knockFreq = 350f + 650f * Rand01(); }
                    _knockPhase += _knockFreq / _sr; if (_knockPhase > 1f) _knockPhase -= 1f;
                    _knock = (Mathf.Sin(_knockPhase * 2f * Mathf.PI) * 0.7f + Noise() * 0.3f) * _knockEnv; _knockEnv *= knockDecay;
                    float outside = wash * 0.32f + _tick * 0.05f;
                    _muff1 += (wash - _muff1) * muffK; _muff2 += (_muff1 - _muff2) * muffK;
                    float inside = _muff2 * 0.55f + _knock * 0.10f;
                    o = Mathf.Lerp(outside, inside, _interior);
                    o *= _level * Mathf.Lerp(1f, 0.25f, _cover) * _vol;
                }
                for (int c = 0; c < channels; c++) data[f * channels + c] = o;
            }
        }
    }
}
