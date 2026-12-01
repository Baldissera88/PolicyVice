namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.Windows.Forms;


    // Whether short animations run. They are off when Windows has "Show animations in Windows" or its visual
    // effects turned off, and over Remote Desktop, where every frame is sent over the network.
    public static class Fx
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool SystemParametersInfo(int action, int param, ref int value, int winIni);

        const int SPI_GETCLIENTAREAANIMATION = 0x1042;

        public static bool On
        {
            get
            {
                try
                {
                    if (!System.Windows.Forms.SystemInformation.UIEffectsEnabled) return false;
                    if (System.Windows.Forms.SystemInformation.TerminalServerSession) return false;
                }
                catch (Exception) { }
                try
                {
                    int on = 1;
                    if (SystemParametersInfo(SPI_GETCLIENTAREAANIMATION, 0, ref on, 0) && on == 0) return false;
                }
                catch (Exception) { }
                return true;
            }
        }

        public static float EaseOut(float t)
        {
            if (t < 0) t = 0;
            if (t > 1) t = 1;
            float u = 1 - t;
            return 1 - u * u * u;
        }

        public static float EaseInOut(float t)
        {
            if (t < 0) t = 0;
            if (t > 1) t = 1;
            return t < 0.5f ? 4 * t * t * t : 1 - (float)Math.Pow(-2 * t + 2, 3) / 2;
        }
    }

    // A value that eases out from where it is to a target in Ms milliseconds and calls back to repaint on the way.
    // With animations off it jumps to the target.
    public sealed class Tween : IDisposable
    {
        public float Value;
        public readonly int Ms;
        readonly Action changed;
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        float from, to;
        int start;

        public Tween(Action changed, int ms)
        {
            this.changed = changed;
            Ms = ms;
            timer.Interval = 15;
            timer.Tick += delegate { Step(); };
        }

        public bool Running
        {
            get { return timer.Enabled; }
        }

        public void Snap(float v)
        {
            timer.Stop();
            Value = from = to = v;
        }

        public void To(float target)
        {
            if (target == to && (timer.Enabled || Value == target)) return;
            if (!Fx.On || Ms <= 0) { Snap(target); changed(); return; }
            from = Value;
            to = target;
            start = Environment.TickCount;
            timer.Start();
        }

        void Step()
        {
            float t = Math.Min(1f, (Environment.TickCount - start) / (float)Ms);
            Value = from + (to - from) * Fx.EaseOut(t);
            if (t >= 1f) { Value = to; timer.Stop(); }
            changed();
        }

        public void Dispose()
        {
            timer.Dispose();
        }
    }
    public static class Motion
    {
        public static readonly Func<float, float> Linear = delegate (float t) { return t; };
        public static readonly Func<float, float> EaseOut = delegate (float t) { float u = 1f - t; return 1f - u * u * u; };
        public static readonly Func<float, float> EaseInOut = delegate (float t) { return t < 0.5f ? 4f * t * t * t : 1f - (float)Math.Pow(-2f * t + 2f, 3) / 2f; };

        sealed class Run
        {
            public object Key;
            public float From, To;
            public int Ms;
            public DateTime Start;
            public Func<float, float> Ease;
            public Action<float> Step;
            public bool Dead;
        }

        static readonly List<Run> runs = new List<Run>();
        static Timer timer;
        // False when the user turned animations off in Windows (Settings > Accessibility > Visual effects) or works over
        // Remote Desktop; the one check is Fx.On. Callers can also use it to skip decoration such as spinners.
        public static bool Enabled
        {
            get { return Fx.On; }
        }

        // Animates a value from..to over ms milliseconds. key may be null.
        public static void Animate(float from, float to, int ms, Func<float, float> ease, Action<float> onStep, object key)
        {
            if (onStep == null) return;
            if (key != null) Cancel(key);
            if (ms <= 0 || from == to || !Enabled)
            {
                onStep(to);
                return;
            }
            Run r = new Run();
            r.Key = key;
            r.From = from;
            r.To = to;
            r.Ms = ms;
            r.Start = DateTime.UtcNow;
            r.Ease = ease ?? EaseOut;
            r.Step = onStep;
            runs.Add(r);
            if (timer == null)
            {
                timer = new Timer();
                timer.Interval = 15;
                timer.Tick += Tick;
            }
            if (!timer.Enabled) timer.Start();
        }

        public static void Animate(float from, float to, int ms, Func<float, float> ease, Action<float> onStep)
        {
            Animate(from, to, ms, ease, onStep, null);
        }

        // Stops the run for the key where it is, without a last step.
        public static void Cancel(object key)
        {
            if (key == null) return;
            foreach (Run r in runs) if (Equals(r.Key, key)) r.Dead = true;
        }

        // True while a run for the key has not reached its end.
        public static bool Running(object key)
        {
            foreach (Run r in runs) if (!r.Dead && Equals(r.Key, key)) return true;
            return false;
        }

        static void Tick(object sender, EventArgs e)
        {
            DateTime now = DateTime.UtcNow;
            foreach (Run r in runs.ToArray())
            {
                if (r.Dead) continue;
                float t = (float)((now - r.Start).TotalMilliseconds / r.Ms);
                bool done = t >= 1f;
                float v = done ? r.To : r.From + (r.To - r.From) * r.Ease(Math.Max(0f, t));
                if (done) r.Dead = true;
                try { r.Step(v); }
                catch (Exception) { r.Dead = true; }
            }
            runs.RemoveAll(delegate (Run r) { return r.Dead; });
            if (runs.Count == 0) timer.Stop();
        }
    }
}
