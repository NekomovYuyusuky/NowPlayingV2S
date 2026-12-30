using Newtonsoft.Json;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace NowPlayingCore.NowPlaying
{
    public class PipeListener
    {
        //for static instance
        public static PipeListener? StaticPipeListener;

        public static void MkStaticInstance()
        {
            if (StaticPipeListener == null)
            {
                StaticPipeListener = new PipeListener();
                StaticPipeListener.StartPipeListener();
            }
        }

        //delegate
        public delegate void OnMusicPlayDelegate(SongInfo songInfo);
        public event OnMusicPlayDelegate OnMusicPlay = (songInfo) => { };

        /// <summary>Fired only for songs received via the named pipe
        /// (external players), not for in-process EmitSongInfo calls.</summary>
        public event OnMusicPlayDelegate OnPipeMusicPlay = (songInfo) => { };

        //property
        public SongInfo? LastPlayedSong { get; private set; } = null;

        /// <summary>
        /// Emits a song from an in-process source (e.g. Spotify) through the
        /// same path as pipe-received songs.
        /// </summary>
        public void EmitSongInfo(SongInfo songInfo)
        {
            LastPlayedSong = songInfo;
            OnMusicPlay(songInfo);
        }

        //pipe listener
        private readonly ManualResetEvent stopEvent = new ManualResetEvent(false);
        private readonly List<Task> listenerTasks = new List<Task>();

        // Current pipe name, plus the pre-rename name so an older
        // foobar2000 plugin keeps working until it is rebuilt.
        private static readonly string[] PipeNames = { "NowPlayingV2SPIPE", "NowPlayingTunesV2PIPE" };

        public void StartPipeListener()
        {
            //do not start more than 1 set of tasks.
            if (listenerTasks.Any(t => t.Status == TaskStatus.Running)) return;
            listenerTasks.Clear();
            foreach (var pipeName in PipeNames)
            {
                var name = pipeName;
                listenerTasks.Add(Task.Run(() => RunListener(name)));
            }
        }

        private void RunListener(string pipeName)
        {
                while (true)
                {
                    try
                    {
                        var resetStreamEvent = new AutoResetEvent(false);
                        var stream = new NamedPipeServerStream(pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                        stream.BeginWaitForConnection(ar =>
                        {
                            //WaitOne(0) returns true when state is set
                            if (stopEvent.WaitOne(0)) return;
                            //Must do this to connect to client.
                            stream.EndWaitForConnection(ar);
                            if (!stream.IsConnected) return;
                            var memstream = new MemoryStream();
                            int readret = -1;
                            while (readret != 0)
                            {
                                var buffer = new byte[1024];
                                readret = stream.Read(buffer, 0, buffer.Length);
                                memstream.Write(buffer, 0, readret);
                            }
                            stream.Close();
                            resetStreamEvent.Set();
                            var bary = memstream.ToArray();
                            var rawjson = System.Text.Encoding.UTF8.GetString(bary);
                            var sinfo = JsonConvert.DeserializeObject<SongInfo>(rawjson);
                            if (sinfo != null)
                            {
                                OnPipeMusicPlay(sinfo);
                                EmitSongInfo(sinfo);
                            }
                        }, null);

                        //Wait for stop event
                        //WaitAny will return index of WaitHandle array.(Can distingulish which ResetEvent was set.)
                        if (WaitHandle.WaitAny(new WaitHandle[] { resetStreamEvent, stopEvent }) == 1)
                        {
                            //When stopEvent is called, close stream and escape listnertask.
                            stream.Close();
                            return;
                        }
                        //do nothing when resetStreamEvent is set.(Just keep looping)
                    }
                    catch { }
                }
        }

        public void StopPipeListener()
        {
            if (listenerTasks.Any(t => t.Status == TaskStatus.Running))
            {
                stopEvent.Set();
                try { Task.WaitAll(listenerTasks.ToArray(), TimeSpan.FromSeconds(5)); }
                catch { /* shutting down anyway */ }
                stopEvent.Reset();
            }
        }
    }
}
