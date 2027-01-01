// Todo el audio de Windows va en un hilo aparte: aunque abrir o reproducir tarde, el juego no se detiene.
// Aquí solo pasan textos; nada de este hilo toca objetos de Unity.
using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace ZombieInfectionMod
{
    internal static class AudioThread
    {
        [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
        private static extern int mciSendStringW(string command, StringBuilder reply, int length, IntPtr window);

        [StructLayout(LayoutKind.Sequential)]
        private struct Msg
        {
            public IntPtr Window;
            public uint Message;
            public IntPtr WParam, LParam;
            public uint Time;
            public int X, Y;
        }

        [DllImport("user32.dll")] private static extern bool PeekMessageW(out Msg msg, IntPtr window, uint min, uint max, uint remove);
        [DllImport("user32.dll")] private static extern IntPtr DispatchMessageW(ref Msg msg);

        private static readonly BlockingCollection<(string Command, Action Done)> Queue = new();
        private static Thread thread;

        // Las órdenes se ejecutan en el orden en que llegan; "done" solo se llama si salió bien
        public static void Send(string command, Action done = null)
        {
            if (thread == null)
            {
                thread = new Thread(Run) { IsBackground = true, Name = "ZombieAudio" };
                thread.SetApartmentState(ApartmentState.STA);
                thread.Start();
            }
            Queue.Add((command, done));
        }

        private static void Run()
        {
            while (true)
            {
                try
                {
                    if (Queue.TryTake(out var item, 30))
                    {
                        var watch = Stopwatch.StartNew();
                        int error = mciSendStringW(item.Command, null, 0, IntPtr.Zero);
                        if (error != 0 || watch.ElapsedMilliseconds > 200)
                            Plugin.Logger.LogWarning($"Audio: '{item.Command}' -> error {error}, {watch.ElapsedMilliseconds} ms");
                        if (error == 0) item.Done?.Invoke();
                    }
                    // El reproductor de Windows crea una ventana oculta en este hilo: hay que atender sus mensajes
                    while (PeekMessageW(out var msg, IntPtr.Zero, 0, 0, 1)) DispatchMessageW(ref msg);
                }
                catch (Exception ex) { Plugin.Logger.LogError($"Error en el audio: {ex}"); }
            }
        }
    }
}
