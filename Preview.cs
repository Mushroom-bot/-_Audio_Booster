using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.IO;
using System.Windows.Controls;
using System.Collections.Generic;
using System.Diagnostics;
class Preview{
 [STAThread] static int Main(string[] args){
  try{
   var app=new Application();
   var ui=new PanelUI();
   var root=(FrameworkElement)ui.Win.Content;
   var list=new List<Choice>();ui.Fill(list,null,null);
   Draw(root,"idle.png");
   list.Add(new Choice{Instance="test",Pid=13864,ProcessName="Music Player",Device="Speakers 01 (ASIOVADPRO Driver)",State=1,Original=1});
   ui.Fill(list,"test",null);
   Draw(root,"preview.png");
   ((Slider)ui.Win.FindName("Gain")).Value=200;
   ui.SetMeter(.789,.31);
   Draw(root,"meter.png");
   var rows=Sessions.Scan();
   foreach(var row in rows)Console.WriteLine(row.Label+" "+row.Device);
   return 0;
  }catch(Exception e){Console.WriteLine(e);return 1;}
 }
 static void Draw(FrameworkElement root,string path){
  root.Measure(new Size(560,710));root.Arrange(new Rect(0,0,560,710));root.UpdateLayout();
  var bmp=new RenderTargetBitmap(560,710,96,96,PixelFormats.Pbgra32);bmp.Render(root);
  PngBitmapEncoder enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));
  using(var f=File.Create(path))enc.Save(f);
 }
}

