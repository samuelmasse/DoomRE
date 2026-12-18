namespace DoomRE;

/// <summary>Hardware-accurate 2-operator YM3812 OPL2 channel with exact LogSin/Exp ROMs and 49,716 Hz clock.</summary>
internal struct Opl2Channel
{
    internal const int HardwareSampleRate = 49716;
    private const int EnvMax = 511;
    private const byte FlagAm = 0x80;
    private const byte FlagVib = 0x40;
    private const byte FlagEgHold = 0x20;
    private const byte FlagKsr = 0x10;

    private static readonly int[] MultTable = [1, 2, 4, 6, 8, 10, 12, 14, 16, 18, 20, 20, 24, 24, 30, 30];
    private static readonly int[] KslTable = [0, 32, 40, 45, 48, 51, 53, 55, 56, 58, 59, 60, 61, 62, 63, 64];
    private static readonly int[] KslShifts = [8, 1, 2, 0];
    private static readonly byte[] EgIncTable =
    [
        0, 1, 0, 1, 0, 1, 0, 1,
        0, 1, 0, 1, 1, 1, 0, 1,
        0, 1, 1, 1, 0, 1, 1, 1,
        0, 1, 1, 1, 1, 1, 1, 1,
    ];
    private static readonly int[] VibTable = [0, 1, 2, 1, 0, -1, -2, -1];
    private static readonly ushort[] LogSinTable = BuildLogSinTable();
    private static readonly ushort[] ExpTable = BuildExpTable();

    internal Opl2OpConfig ModCfg;
    internal Opl2OpRuntime ModRt;
    internal Opl2OpConfig CarCfg;
    internal Opl2OpRuntime CarRt;
    internal int FNum;
    internal int Block;
    internal byte Feedback;
    internal bool Additive;

    /// <summary>Gets whether this channel's carrier envelope is still audible.</summary>
    internal readonly bool IsAudible => CarRt.EnvStage != 0 && CarRt.EnvLevel < EnvMax;

    /// <summary>Configures both operators from a <see cref="WadGenMidiVoice"/> and triggers hardware Key-On.</summary>
    internal void KeyOn(WadGenMidiVoice patch, int fnum, int block, int carTl, int modTl)
    {
        FNum = Math.Clamp(fnum, 0, 1023);
        Block = Math.Clamp(block, 0, 7);
        Feedback = (byte)((patch.Feedback >> 1) & 0x07);
        Additive = (patch.Feedback & 1) != 0;

        ModCfg = BuildOpConfig(
            patch.ModTremoloVibrato,
            patch.ModAttackDecay,
            patch.ModSustainRelease,
            patch.ModWaveform,
            patch.ModKeyScaleLevel,
            modTl);
        CarCfg = BuildOpConfig(
            patch.CarTremoloVibrato,
            patch.CarAttackDecay,
            patch.CarSustainRelease,
            patch.CarWaveform,
            patch.CarKeyScaleLevel,
            carTl);

        ModRt = StartOperator(in ModCfg, FNum, Block);
        CarRt = StartOperator(in CarCfg, FNum, Block);
    }

    /// <summary>Updates pitch registers (<c>0xA0</c>/<c>0xB0</c>) for pitch bends without retriggering envelopes.</summary>
    internal void SetPitch(int fnum, int block)
    {
        FNum = Math.Clamp(fnum, 0, 1023);
        Block = Math.Clamp(block, 0, 7);
        UpdateKeyScale(in ModCfg, ref ModRt, FNum, Block);
        UpdateKeyScale(in CarCfg, ref CarRt, FNum, Block);
    }

    /// <summary>Updates carrier (and additive modulator) output attenuation in real time.</summary>
    internal void SetAttenuation(int carTl, int modTl)
    {
        CarCfg.TotalLevel = (byte)Math.Clamp(carTl, 0, 63);

        if (Additive)
            ModCfg.TotalLevel = (byte)Math.Clamp(modTl, 0, 63);
    }

    /// <summary>Transitions both operators to YM3812 Release stage.</summary>
    internal void KeyOff()
    {
        if (ModRt.EnvStage != 0)
            ModRt.EnvStage = 4;

        if (CarRt.EnvStage != 0)
            CarRt.EnvStage = 4;
    }

    /// <summary>Advances one hardware sample at 49,716 Hz and returns signed 13-bit channel output.</summary>
    internal int Sample(uint egClock, int amAtten, int vibStep)
    {
        if (CarRt.EnvStage == 0)
            return 0;

        StepEnvelope(in ModCfg, ref ModRt, egClock);
        StepEnvelope(in CarCfg, ref CarRt, egClock);

        if (CarRt.EnvStage == 0)
            return 0;

        var modFNum = ApplyVibrato(FNum, ModCfg.FlagsWave, vibStep);
        var carFNum = ApplyVibrato(FNum, CarCfg.FlagsWave, vibStep);
        var modStep = (uint)((((modFNum << Block) >> 1) * MultTable[ModCfg.Mult]) >> 1);
        var carStep = (uint)((((carFNum << Block) >> 1) * MultTable[CarCfg.Mult]) >> 1);

        var fbOffset = Feedback != 0 ? ((ModRt.Out0 + ModRt.Out1) << Feedback) >> 9 : 0;
        var modPhase = (int)((ModRt.PhaseAcc >> 9) + (uint)fbOffset) & 0x3FF;
        var modOut = EvalOperator(modPhase, ComputeAtten(in ModCfg, in ModRt, amAtten), (byte)(ModCfg.FlagsWave & 3));
        ModRt.Out1 = ModRt.Out0;
        ModRt.Out0 = (short)modOut;
        ModRt.PhaseAcc += modStep;

        var carModOffset = Additive ? 0 : modOut;
        var carPhase = (int)((CarRt.PhaseAcc >> 9) + (uint)carModOffset) & 0x3FF;
        var carOut = EvalOperator(carPhase, ComputeAtten(in CarCfg, in CarRt, amAtten), (byte)(CarCfg.FlagsWave & 3));
        CarRt.PhaseAcc += carStep;

        return Additive ? modOut + carOut : carOut;
    }

    private static Opl2OpConfig BuildOpConfig(byte tv, byte ad, byte sr, byte wave, byte ksl, int tl)
    {
        var slBits = (sr >> 4) & 0x0F;
        return new()
        {
            Mult = (byte)(tv & 0x0F),
            TotalLevel = (byte)Math.Clamp(tl, 0, 63),
            KslShift = (byte)((ksl >> 6) & 3),
            AttackRate = (byte)((ad >> 4) & 0x0F),
            DecayRate = (byte)(ad & 0x0F),
            SustainLevel = (byte)(slBits == 15 ? 31 : slBits),
            ReleaseRate = (byte)(sr & 0x0F),
            FlagsWave = (byte)((tv & 0xF0) | (wave & 0x03)),
        };
    }

    private static Opl2OpRuntime StartOperator(in Opl2OpConfig cfg, int fnum, int block)
    {
        var rt = new Opl2OpRuntime();
        UpdateKeyScale(in cfg, ref rt, fnum, block);
        var effAttack = Math.Min(63, (cfg.AttackRate << 2) + rt.KsrRate);
        var instantAttack = cfg.AttackRate != 0 && effAttack >= 60;
        rt.EnvLevel = instantAttack ? 0 : EnvMax;
        rt.EnvStage = (byte)(instantAttack ? 2 : cfg.AttackRate == 0 ? 0 : 1);
        return rt;
    }

    private static void UpdateKeyScale(in Opl2OpConfig cfg, ref Opl2OpRuntime rt, int fnum, int block)
    {
        var keyCode = (block << 1) | ((fnum >> 9) & 1);
        rt.KsrRate = (cfg.FlagsWave & FlagKsr) != 0 ? keyCode : keyCode >> 2;
        var kslRaw = KslTable[(fnum >> 6) & 0x0F] - ((7 - block) << 3);
        rt.KslAtten = kslRaw > 0 ? (kslRaw << 2) >> KslShifts[cfg.KslShift] : 0;
    }

    private static void StepEnvelope(in Opl2OpConfig cfg, ref Opl2OpRuntime rt, uint egClock)
    {
        if (rt.EnvStage == 2 && (rt.EnvLevel >> 4) >= cfg.SustainLevel)
            rt.EnvStage = (cfg.FlagsWave & FlagEgHold) != 0 ? (byte)3 : (byte)4;

        var regRate = rt.EnvStage switch
        {
            1 => cfg.AttackRate,
            2 => cfg.DecayRate,
            4 => cfg.ReleaseRate,
            _ => (byte)0,
        };

        if (regRate == 0)
            return;

        var effRate = Math.Min(63, (regRate << 2) + rt.KsrRate);
        var rateHi = effRate >> 2;
        var inc = ComputeEnvelopeInc(rateHi, effRate & 3, egClock);

        if (inc != 0)
            AdvanceEnvelopeLevel(in cfg, ref rt, rateHi, inc);
    }

    private static void AdvanceEnvelopeLevel(in Opl2OpConfig cfg, ref Opl2OpRuntime rt, int rateHi, int inc)
    {
        if (rt.EnvStage == 1)
        {
            rt.EnvLevel = rateHi >= 15 ? 0 : rt.EnvLevel + ((~rt.EnvLevel * inc) >> 3);

            if (rt.EnvLevel <= 0)
            {
                rt.EnvLevel = 0;
                rt.EnvStage = 2;
            }

            return;
        }

        rt.EnvLevel += inc;

        if (rt.EnvStage == 2 && (rt.EnvLevel >> 4) >= cfg.SustainLevel)
        {
            rt.EnvLevel = Math.Min(EnvMax, rt.EnvLevel);
            rt.EnvStage = (cfg.FlagsWave & FlagEgHold) != 0 ? (byte)3 : (byte)4;
            return;
        }

        if (rt.EnvLevel >= EnvMax)
        {
            rt.EnvLevel = EnvMax;
            rt.EnvStage = 0;
        }
    }

    private static int ComputeEnvelopeInc(int rateHi, int rateLo, uint egClock)
    {
        if (rateHi >= 15)
            return 4;

        var shift = Math.Max(0, 12 - rateHi);

        if ((egClock & ((1u << shift) - 1u)) != 0)
            return 0;

        var stepIdx = (int)((egClock >> shift) & 7u);
        var inc = EgIncTable[(rateLo << 3) | stepIdx];
        return rateHi > 12 ? inc << (rateHi - 12) : inc;
    }

    private static int ApplyVibrato(int fnum, byte flagsWave, int vibStep)
    {
        if ((flagsWave & FlagVib) == 0)
            return fnum;

        var dir = VibTable[vibStep & 7];
        var mag = ((fnum >> 7) * Math.Abs(dir)) >> 2;
        var delta = dir < 0 ? -mag : mag;
        return Math.Clamp(fnum + delta, 0, 1023);
    }

    private static int ComputeAtten(in Opl2OpConfig cfg, in Opl2OpRuntime rt, int amAtten)
    {
        var atten = (cfg.TotalLevel << 2) + rt.KslAtten + rt.EnvLevel;

        if ((cfg.FlagsWave & FlagAm) != 0)
            atten += amAtten;

        return atten << 3;
    }

    private static int EvalOperator(int phase10, int atten12, byte wave)
    {
        var q = phase10 & 0xFF;
        var neg = false;

        switch (wave)
        {
            case 0:
                if ((phase10 & 0x100) != 0)
                    q = 0xFF - q;

                neg = (phase10 & 0x200) != 0;
                break;

            case 1:
                if ((phase10 & 0x200) != 0)
                    return 0;

                if ((phase10 & 0x100) != 0)
                    q = 0xFF - q;

                break;

            case 2:
                if ((phase10 & 0x100) != 0)
                    q = 0xFF - q;

                break;

            default:
                if ((phase10 & 0x100) != 0)
                    return 0;

                break;
        }

        var level = LogSinTable[q] + atten12;

        if (level >= 0x1800)
            return 0;

        var val = (ExpTable[level & 0xFF] << 1) >> (level >> 8);
        return neg ? -val : val;
    }

    private static ushort[] BuildLogSinTable()
    {
        var table = new ushort[256];

        for (var i = 0; i < 256; i++)
        {
            var v = Math.Sin((i + 0.5) * Math.PI / 512.0);
            table[i] = (ushort)Math.Round(-Math.Log2(v) * 256.0);
        }

        return table;
    }

    private static ushort[] BuildExpTable()
    {
        var table = new ushort[256];

        for (var i = 0; i < 256; i++)
            table[i] = (ushort)((int)Math.Round((Math.Pow(2.0, (255 - i) / 256.0) - 1.0) * 1024.0) + 1024);

        return table;
    }
}
