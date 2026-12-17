using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;

namespace Lunalo
{
    static class VoiceChecks
    {
        public static async Task Run()
        {
            Disk.Testing = true;
            using var log = new StreamWriter(Disk.Cache("voice-test.txt")) { AutoFlush = true };
            using var engine = new Engine(new Options { Router = false }, new Journal());
            int launches = 0;
            engine.OpenSite = (url,token) =>
            {
                if (new Uri(url).Host.Replace("www.","") != "youtube.com") throw new Exception("Unexpected URL");
                launches++;
                return Task.FromResult(IntPtr.Zero);
            };
            engine.Update = (p,t) => log.WriteLine(p+" "+t);
            var ct = CancellationToken.None;
            await engine.Run("open youtube",null,IntPtr.Zero,ct);
            if (launches != 1 || Engine.DirectRequest("don't open youtube") || Engine.DirectRequest("How do I minimize a window?"))
                throw new Exception("Typed command failed");
            log.WriteLine("Typed command and exclusions OK");

            // Exercise the actual output driver with silence. Inject a different signal into the input path.
            var stream = new Duplex();
            using var source = new CancellationTokenSource();
            int events = 0;
            stream.Started += () => { events++; source.Cancel(); };
            var signal = new byte[32000];
            var rng = new Random(23);
            rng.NextBytes(signal);
            using (new Playback(signal,0,signal.Length,16000))
                for(int i=0;i<4;i++)
                {
                    stream.Push(signal.Skip(i*1280).Take(1280).ToArray(),true);
                    await Task.Delay(40);
                }
            if(events!=0) throw new Exception("Echo gate");
            log.WriteLine("Correlated echo ignored");
            var output = Voice.Play(Voice.Wav(new byte[96000]),-1,source.Token);
            await Task.Delay(70);
            if (output.IsCompleted) { await output; throw new Exception("Speaker stopped early"); }
            var sw = Stopwatch.StartNew();
            var syllable = new byte[1280];
            for(int j=0;j<640;j++) Buffer.BlockCopy(BitConverter.GetBytes((short)(4000*Math.Sin(.15*j))),0,syllable,j*2,2);
            for(int i=0;i<3;i++){await Task.Delay(40);stream.Push(syllable,true);}
            try { await output; } catch (OperationCanceledException) { }
            if (events != 1 || sw.ElapsedMilliseconds>1000) throw new Exception("Barge-in failed");
            log.WriteLine("Output interrupted in "+sw.ElapsedMilliseconds+" ms including onset");
            for(int i=0;i<13;i++)stream.Push(new byte[1280],true);
            if (stream.Take()==null) throw new Exception("Lost speech onset");
            var command = Voice.SystemVoice("Open YouTube.", "");
            int rate = BitConverter.ToInt32(command,24);
            int offset = 12;
            while(BitConverter.ToInt32(command,offset)!=0x61746164)offset+=8+BitConverter.ToInt32(command,offset+4);
            int length=BitConverter.ToInt32(command,offset+4);
            var pcm = new byte[length*16000/rate+24000];
            for(int j=0; j<length*8000/rate;j++)
                Buffer.BlockCopy(command,offset+8+2*(j*rate/16000),pcm,2*j,2);
            for(int i=0;i+1280<=pcm.Length;i+=1280)
                if(stream.Push(pcm.Skip(i).Take(1280).ToArray(),true))break;
            var utterance=stream.Take();
            if(utterance==null || events!=2)throw new Exception("Second turn not detected");
            await engine.Run("",utterance,IntPtr.Zero,ct);
            if(launches!=2)throw new Exception("Spoken launch failed");
            var reply=await engine.Models.Speak("Opening YouTube.",ct);
            if(reply.Length<1024)throw new Exception("Speech generation failed");
            log.WriteLine("Neural female reply "+reply.Length+" bytes");
            sw.Restart();
            await engine.Models.StreamSpeech("Opening YouTube. What would you like to watch?", -1, ct,
                () => log.WriteLine("First streaming packet " + sw.ElapsedMilliseconds + " ms"), true);
            log.WriteLine("Stream completed " + sw.ElapsedMilliseconds + " ms");
            using var interrupt = new CancellationTokenSource();
            var active = new Duplex();
            active.Started += interrupt.Cancel;
            var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            Task playback = engine.Models.StreamSpeech("I am speaking while you can interrupt me at any point.", -1, interrupt.Token,
                () => started.TrySetResult(true), true);
            if (await Task.WhenAny(started.Task,playback) == playback) { await playback; throw new Exception("No playback"); }
            sw.Restart();
            for(int i=0;i<3;i++){await Task.Delay(40);active.Push(syllable,true);}
            try { await playback; } catch(Exception) when(interrupt.IsCancellationRequested) { }
            if (!interrupt.IsCancellationRequested || sw.ElapsedMilliseconds > 1500) throw new Exception("Neural stream interruption failed");
            log.WriteLine("Neural stream interrupted in "+sw.ElapsedMilliseconds+" ms including onset");
            log.WriteLine("PASS");
        }
    }
}
