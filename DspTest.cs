using System;
using System.IO;
using System.Diagnostics;
class TestLimiter {
 static void Main(){
  var rng=new Random(40);
  foreach(int sampleRate in new[]{32000,44100,48000,88200,96000,192000}){
   var lad=new Limiter(sampleRate);
   var watch=Stopwatch.StartNew();double top=0,mismatch=0,pure=0;
   using(var file=new BinaryWriter(File.Create("dsp"+sampleRate+".bin"))){
    for(int i=0;i<sampleRate*5;i++){
     double a;
     if(i<sampleRate)a=.11*Math.Sin(2*Math.PI*1000*i/sampleRate);
     else if(i<2*sampleRate)a=Math.Sin(2*Math.PI*.25*i+Math.PI/4)*1.40;
     else if(i<3*sampleRate)a=(i%1599)==0?1:0;
     else if(i<4*sampleRate)a=rng.NextDouble()*2-1;
     else a=.98*Math.Sin(2*Math.PI*(i-4*sampleRate)*(i-4*sampleRate)*.245/sampleRate);
     float l,r;lad.Frame(a,-.5*a,i<sampleRate?2:4,1,out l,out r);
     if(i>sampleRate*.85&&i<sampleRate)pure=Math.Max(pure,Math.Abs(l-.22*Math.Sin(2*Math.PI*1000*(i-lad.Delay)/sampleRate)));
     top=Math.Max(top,Math.Abs(l));mismatch=Math.Max(mismatch,Math.Abs(l*.5+r));
     file.Write(l);
    }
    Console.WriteLine("fs="+sampleRate+" max="+top+" stereo err="+mismatch+" linear error="+pure+" cpu_ms/5s="+watch.ElapsedMilliseconds);
    if(!(top<=.794329 && mismatch<1e-6 && pure<1e-6))throw new Exception("failed");
    float bad1,bad2;
    for(int i=0;i<sampleRate/10;i++){lad.Frame(double.NaN,double.NegativeInfinity,double.PositiveInfinity,0,out bad1,out bad2);if(double.IsNaN(bad1)||double.IsNaN(bad2))throw new Exception("invalid");}
   }
  }
 }
}
