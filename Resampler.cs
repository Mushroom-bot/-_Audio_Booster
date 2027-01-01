using System;

// Polyphase fractional delay for small clock drift, shared between both channels.
sealed class Resampler {
 const int Phases=1024, Width=32;
 readonly double[] kernel=new double[(Phases+1)*Width];
 readonly float[] history=new float[Width*2];
 double offset;
 public Resampler(){
  for(int p=0;p<=Phases;p++){
   double sum=0;
   for(int j=0;j<Width;j++){
    double x=j-(Width/2-1)-p/(double)Phases;
    double window=.42+.5*Math.Cos(Math.PI*x/(Width/2))+.08*Math.Cos(2*Math.PI*x/(Width/2));
    double h= Math.Abs(x)<1e-13 ? 1 : Math.Sin(Math.PI*x)/(Math.PI*x)*window;
    kernel[p*Width+j]=h;sum+=h;
   }
   for(int j=0;j<Width;j++)kernel[p*Width+j]/=sum;
  }
 }
 public void Reset(){offset=0;Array.Clear(history,0,history.Length);}
 public int Convert(float[] input,int frames,float[] output,double ratio){
  int n=0;
  while(offset<frames){
   int center=(int)offset;
   int loc=(int)((offset-center)*Phases+.5)*Width;
   int pos=2*(center-Width+1);double l=0,r=0;
   for(int j=0;j<Width;j++,pos+=2){
    double h=kernel[loc+j];
    if(pos<0){l+=h*history[pos+Width*2];r+=h*history[pos+Width*2+1];}
    else {l+=h*input[pos];r+=h*input[pos+1];}
   }
   output[2*n]=(float)Math.Max(-.89,Math.Min(.89,l));
   output[2*n+1]=(float)Math.Max(-.89,Math.Min(.89,r));
   offset+=ratio;n++;
  }
  if(frames<Width){
   Array.Copy(history,frames*2,history,0,(Width-frames)*2);
   Array.Copy(input,0,history,(Width-frames)*2,frames*2);
  }else Array.Copy(input,(frames-Width)*2,history,0,Width*2);
  offset-=frames;
  return n;
 }
}
