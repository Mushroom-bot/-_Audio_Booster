import numpy as np,glob
for fn in glob.glob("dsp*.bin"):
 s = np.fromfile(fn,dtype=np.float32).astype(float)
 peak=0
 # Separate 16x Blackman-windowed sinc reconstruction using 96 taps.
 for k in range(16):
  x=np.arange(-48,48)+k/16
  fir=np.sinc(x)*(.42+.5*np.cos(np.pi*x/48)+.08*np.cos(2*np.pi*x/48))
  peak=max(peak,np.max(np.abs(np.convolve(s,fir/fir.sum(),mode='same'))))
 print(fn, "peak",round(peak,5), "dB", round(20*np.log10(peak),4))
 assert peak < 1
