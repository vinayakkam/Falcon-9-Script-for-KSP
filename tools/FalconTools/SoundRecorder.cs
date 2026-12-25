// Records the game's sound to a WAV file (for launch videos): only what KSP itself plays, nothing else from the PC.
// Unity hands every mixed audio block to a component that sits next to the AudioListener.
//
// Started with the test command "sound <file.wav>" and stopped with "sound stop" (AutoTest.cs) or when the flight ends.
// <file.wav>.start holds the UTC time of the first sample in microseconds, to line the sound up with a screen recording.
using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace FalconTools
{
    public class SoundRecorder : MonoBehaviour
    {
        static SoundRecorder current;
        static readonly object gate = new object();
        static FileStream file;
        static byte[] block = new byte[0];
        static string startFile;
        static int rate, channels;
        static long written;

        public static void Begin(string path)
        {
            End();
            lock (gate)
            {
                rate = AudioSettings.outputSampleRate;
                channels = 0;
                written = 0;
                startFile = path + ".start";
                file = new FileStream(path, FileMode.Create);
                file.Write(new byte[44], 0, 44);   // header, filled in at the end
            }
            Attach();
            Debug.Log("[FalconTools] recording the game sound to " + path);
        }

        // KSP moves to another listener now and then (vessel switch): call regularly while recording.
        public static void Attach()
        {
            if (file == null) return;
            AudioListener ear = FindObjectOfType<AudioListener>();
            if (ear == null || current != null && current.gameObject == ear.gameObject) return;
            if (current != null) Destroy(current);
            current = ear.gameObject.AddComponent<SoundRecorder>();
        }

        public static void End()
        {
            lock (gate)
            {
                if (file == null) return;
                int ch = Math.Max(1, channels);
                file.Position = 0;
                BinaryWriter w = new BinaryWriter(file);
                w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write((int)(36 + written));
                w.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); w.Write(16); w.Write((short)1); w.Write((short)ch);
                w.Write(rate); w.Write(rate * ch * 2); w.Write((short)(ch * 2)); w.Write((short)16);
                w.Write(Encoding.ASCII.GetBytes("data")); w.Write((int)written);
                w.Flush();
                file.Close();
                file = null;
            }
            if (current != null) Destroy(current);
            current = null;
            Debug.Log("[FalconTools] game sound recorded, " + written / 1000000 + " MB");
        }

        void OnAudioFilterRead(float[] data, int ch)   // audio thread
        {
            lock (gate)
            {
                if (file == null || current != this) return;
                if (channels == 0)
                {
                    channels = ch;
                    File.WriteAllText(startFile, ((DateTime.UtcNow - new DateTime(1970, 1, 1)).Ticks / 10).ToString());
                }
                if (block.Length != data.Length * 2) block = new byte[data.Length * 2];
                for (int i = 0; i < data.Length; i++)
                {
                    short v = (short)(Math.Max(-1f, Math.Min(1f, data[i])) * 32767);
                    block[2 * i] = (byte)v;
                    block[2 * i + 1] = (byte)(v >> 8);
                }
                file.Write(block, 0, block.Length);
                written += block.Length;
            }
        }
    }
}
