using System;

// Stereo-linked limiter. A 4x windowed-sinc peak estimate looks between samples.
// Delay exceeds both smoothing windows, so attack settles before the peak arrives.
sealed class Limiter {
 public const double Ceiling=0.7943282347242815; // -2 dBFS
 const int Radius=48, Taps=Radius*2;
 const int Size=4096, Mask=Size-1;
 readonly double[] left=new double[Size],right=new double[Size];
 readonly double[] phase=new double[3*Taps];
 readonly double[] peaks=new double[Size],one=new double[Size],two=new double[Size];
 readonly long[] positions=new long[Size];
 readonly int span,window,hold;
 readonly double release,slew;
 long index,first,end;
 double envelope=1,sum1,sum2,level;
 public double PeakIn,PeakOut,Reduction;
 public int Delay {get{return span+Radius;}}
 public Limiter(int rate){
  if(rate<16000 || rate>192000)throw new ArgumentOutOfRangeException("rate");
  window=(int)Math.Round(rate*.003);span=window*2+8;hold=span+Taps;
  release=1-Math.Exp(-1.0/(rate*.125));slew=1-Math.Exp(-1.0/(rate*.045));
  for(int i=0;i<Size;i++)one[i]=two[i]=1;
  sum1=sum2=window;
  for(int p=0;p<3;p++){
   double sum=0;
   for(int k=0;k<Taps;k++){
    double x=k-Radius+1-(p+1)*.25;
    double w=.42+.50*Math.Cos(Math.PI*x/Radius)+.08*Math.Cos(2*Math.PI*x/Radius);
    double a=w*Math.Sin(Math.PI*x)/(Math.PI*x);phase[p*Taps+k]=a;sum+=a;
   }
   for(int k=0;k<Taps;k++)phase[p*Taps+k]/=sum;
  }
 }
 public void ResetMeters(){PeakIn=PeakOut=Reduction=0;}
 public void Frame(double a,double b,double gain,double fade,out float l,out float r){
  if(!(a>=-4 && a<=4))a=0;if(!(b>=-4 && b<=4))b=0;
  if(!(gain>=0 && gain<=4))gain=0;
  if(!(fade>=0 && fade<=1))fade=0;
  level+=(gain-level)*slew;
  PeakIn=Math.Max(PeakIn,Math.Max(Math.Abs(a),Math.Abs(b)));
  int i=(int)index&Mask;
  left[i]=a*level*fade;right[i]=b*level*fade;
  int center=(i-Radius)&Mask;
  double peak=Math.Max(Math.Abs(left[center]),Math.Abs(right[center]));
  for(int p=0;p<3;p++){
   double x=0,y=0;
   for(int k=0;k<Taps;k++){
    int pos=(i-Taps+1+k)&Mask;double c=phase[p*Taps+k];
    x+=left[pos]*c;y+=right[pos]*c;
   }
   peak=Math.Max(peak,Math.Max(Math.Abs(x),Math.Abs(y)));
  }
  while(first<end && positions[(int)first&Mask]<index-hold)first++;
  while(first<end && peaks[(int)(end-1)&Mask]<=peak)end--;
  peaks[(int)end&Mask]=peak;positions[(int)end&Mask]=index;end++;
  double top=peaks[(int)first&Mask];
  envelope=Math.Min(top>Ceiling?Ceiling/top:1.0,envelope+(1.0-envelope)*release);
  sum1+=envelope-one[(i-window)&Mask];one[i]=envelope;
  sum2+=sum1/window-two[(i-window)&Mask];two[i]=sum1/window;
  double applied=Math.Min(1,Math.Max(0,sum2/window));
  int o=(i-Delay)&Mask;
  l=(float)Math.Max(-Ceiling,Math.Min(Ceiling,left[o]*applied));
  r=(float)Math.Max(-Ceiling,Math.Min(Ceiling,right[o]*applied));
  PeakOut=Math.Max(PeakOut,Math.Max(Math.Abs(l),Math.Abs(r)));
  Reduction=Math.Max(Reduction,1-applied);
  index++;
 }
}

