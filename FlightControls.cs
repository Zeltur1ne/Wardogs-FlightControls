using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Threading;
using System.Collections.Generic;
using System.Linq;

static class Native {
 [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int key);
 [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
 [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h,int id,uint mods,uint key);
 [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h,int id);
 [StructLayout(LayoutKind.Sequential)] public struct RawDevice { public ushort page,usage; public uint flags; public IntPtr target; }
 [DllImport("user32.dll")] public static extern bool RegisterRawInputDevices(RawDevice[] d,uint count,uint size);
 [DllImport("user32.dll")] public static extern uint GetRawInputData(IntPtr h,uint command,IntPtr data,ref uint size,uint header);
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] public static extern IntPtr LoadLibrary(string path);
 [DllImport("vJoyInterface.dll",CallingConvention=CallingConvention.Cdecl)] public static extern bool vJoyEnabled();
 [DllImport("vJoyInterface.dll",CallingConvention=CallingConvention.Cdecl)] public static extern int GetVJDStatus(uint id);
 [DllImport("vJoyInterface.dll",CallingConvention=CallingConvention.Cdecl)] public static extern bool GetVJDAxisExist(uint id,uint axis);
 [DllImport("vJoyInterface.dll",CallingConvention=CallingConvention.Cdecl)] public static extern bool GetVJDAxisMin(uint id,uint axis,out int value);
 [DllImport("vJoyInterface.dll",CallingConvention=CallingConvention.Cdecl)] public static extern bool GetVJDAxisMax(uint id,uint axis,out int value);
 [DllImport("vJoyInterface.dll",CallingConvention=CallingConvention.Cdecl)] public static extern bool AcquireVJD(uint id);
 [DllImport("vJoyInterface.dll",CallingConvention=CallingConvention.Cdecl)] public static extern void RelinquishVJD(uint id);
 [DllImport("vJoyInterface.dll",CallingConvention=CallingConvention.Cdecl)] public static extern bool SetAxis(int value,uint id,uint axis);
}
static class Motion {
 public static double Clamp(double x,double lo,double hi){return Math.Max(lo,Math.Min(hi,x));}
 public static double Approach(double x,double target,double step){return x<target?Math.Min(target,x+step):Math.Max(target,x-step);}
 public static void MapHorizontal(bool firstPerson,double horizontal,double keyboardRoll,out double yaw,out double roll){yaw=firstPerson?Clamp(horizontal,-1,1):0;roll=Clamp(keyboardRoll+(firstPerson?0:horizontal),-1,1);}
}
class MouseWindow {
 struct Sample {public double time;public int x,y;}
 readonly Queue<Sample> samples=new Queue<Sample>();long totalX,totalY;
 public void Add(double time,int x,int y){samples.Enqueue(new Sample{time=time,x=x,y=y});totalX+=x;totalY+=y;}
 public void Read(double now,out double x,out double y){while(samples.Count>0 && now-samples.Peek().time>.05){var s=samples.Dequeue();totalX-=s.x;totalY-=s.y;}x=totalX;y=totalY;}
 public void ClearX(){var old=samples.ToArray();samples.Clear();foreach(var s in old)samples.Enqueue(new Sample{time=s.time,x=0,y=s.y});totalX=0;}
 public void Clear(){samples.Clear();totalX=totalY=0;}
}
class FlightForm:Form {
 readonly Label status=new Label(),meters=new Label();
 readonly NumericUpDown mouse=new NumericUpDown(),rollTime=new NumericUpDown(),collectTime=new NumericUpDown();
 readonly CheckBox invertPitch=new CheckBox(),invertYaw=new CheckBox(),debug=new CheckBox();
 readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer(); readonly Stopwatch clock=Stopwatch.StartNew();
 readonly ComboBox enableKey=new ComboBox(),stopKey=new ComboBox();
 readonly CheckBox enabled=new CheckBox(); bool enableWasDown,stopWasDown; double retryAt;
 IntPtr inspectedWindow; bool inspectedIsGame;
 string EnableName {get{return enableKey.Text;}} string StopName {get{return stopKey.Text;}}
 readonly uint[] axes={0x33,0x31,0x30,0x34}; readonly int[] min=new int[4],max=new int[4];
 bool owned,active; IntPtr target; double roll,collective=.5,yaw,pitch,lastTick;
 readonly MouseWindow mouseWindow=new MouseWindow();long mousePackets; bool firstPerson=false,cameraWasDown; double keyboardRoll;
 public FlightForm(){
  Text="Flight Controls — mouse + keyboard (camera switch)";ClientSize=new Size(620,560);FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=false;
  Font=new Font("Segoe UI",10); BackColor=Color.FromArgb(245,247,250);
  AddLabel("Mouse Y: pitch (always)\nMouse X: roll in third-person / yaw in first-person (C switches)\nA/D: gradual roll     W/S: pitch override     Space/Shift: collective",20,18,580,65);
  AddLabel("Mouse sensitivity",20,88,250,25); SetupNumber(mouse,1,100,8,330,86);
  AddLabel("Roll: seconds from center to full",20,128,300,25); SetupNumber(rollTime,.1m,3,.6m,330,126);
  AddLabel("Collective: seconds from 0 to 100%",20,168,300,25); SetupNumber(collectTime,1,20,5,330,166);
  invertPitch.Text="Invert mouse pitch";invertPitch.SetBounds(20,210,260,25);Controls.Add(invertPitch);
  invertYaw.Text="Invert mouse yaw";invertYaw.SetBounds(320,210,260,25);Controls.Add(invertYaw);
  status.SetBounds(20,255,580,55);status.Text="Enabled — waiting for WARDOGS.";Controls.Add(status);
  meters.SetBounds(20,315,580,40);Controls.Add(meters);
  debug.Text="Debug";debug.SetBounds(485,235,110,25);debug.CheckedChanged+=delegate{mousePackets=0;meters.Text="";};Controls.Add(debug);
  AddLabel("Enable key",20,365,100,25);AddLabel("Stop key",310,365,100,25);
  foreach(string k in new[]{"F6","F7","F8","F9","F10","F11","F12"}){enableKey.Items.Add(k);stopKey.Items.Add(k);}
  enableKey.DropDownStyle=stopKey.DropDownStyle=ComboBoxStyle.DropDownList;
  enableKey.SetBounds(125,362,120,28);stopKey.SetBounds(410,362,120,28);
  enableKey.SelectedItem="F8";stopKey.SelectedItem="F9";Controls.Add(enableKey);Controls.Add(stopKey);
  enabled.Text="Enabled — automatically resume in WARDOGS";enabled.SetBounds(20,405,550,35);enabled.Checked=true;
  enabled.CheckedChanged+=delegate{retryAt=0;if(!enabled.Checked)Stop();else status.Text="Enabled — waiting for WARDOGS.";};Controls.Add(enabled);
  AddLabel("Starts enabled. Tab out to pause; tab back to resume automatically.\nF8 toggles Enabled. F9 disables. Collective setting is retained.\nvJoy 1: Rx = yaw, Y = pitch, X = roll, Ry = collective.\nDisable before typing in the game's chat.",20,460,585,90);
  timer.Interval=10;timer.Tick+=Tick;timer.Start();FormClosing+=delegate{Stop();};
 }
 void AddLabel(string text,int x,int y,int w,int h){var l=new Label();l.Text=text;l.SetBounds(x,y,w,h);Controls.Add(l);}
 void SetupNumber(NumericUpDown n,decimal lo,decimal hi,decimal val,int x,int y){n.DecimalPlaces=1;n.Increment=.1m;n.Minimum=lo;n.Maximum=hi;n.Value=val;n.SetBounds(x,y,130,28);Controls.Add(n);}
 protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);
  var d=new Native.RawDevice{page=1,usage=2,flags=0x100,target=Handle};
  if(!Native.RegisterRawInputDevices(new[]{d},1,(uint)Marshal.SizeOf(typeof(Native.RawDevice)))) status.Text="Could not register mouse input. Reopen this tool.";
 }
 protected override void WndProc(ref Message m){
  if(m.Msg==0xff && active && Native.GetForegroundWindow()==target){
   uint sz=0,header=(uint)(IntPtr.Size==8?24:16);Native.GetRawInputData(m.LParam,0x10000003,IntPtr.Zero,ref sz,header);
   if(sz>=header+24 && sz<4096){IntPtr b=Marshal.AllocHGlobal((int)sz);try{
    if(Native.GetRawInputData(m.LParam,0x10000003,b,ref sz,header)==sz && Marshal.ReadInt32(b)==0){
     int off=(int)header; if((Marshal.ReadInt16(b,off)&1)==0){
      mouseWindow.Add(clock.Elapsed.TotalSeconds,Marshal.ReadInt32(b,off+12),Marshal.ReadInt32(b,off+16));if(debug.Checked)mousePackets++;
     }
    }
   }finally{Marshal.FreeHGlobal(b);}}
  }
  base.WndProc(ref m);
 }
 void Start(){
  target=Native.GetForegroundWindow();if(!IsGame(target))return;
  try{
   if(!Native.vJoyEnabled())throw new Exception("vJoy is not enabled.");
   if(!Native.AcquireVJD(1))throw new Exception("vJoy 1 is busy or unavailable. Stop the UCR profile first.");
   owned=true;
   for(int i=0;i<4;i++)if(!Native.GetVJDAxisExist(1,axes[i])||!Native.GetVJDAxisMin(1,axes[i],out min[i])||!Native.GetVJDAxisMax(1,axes[i],out max[i]))throw new Exception("Enable X, Y, Rx and Ry for vJoy Device 1 in Configure vJoy.");
   active=true;keyboardRoll=0;roll=yaw=pitch=0;firstPerson=false;cameraWasDown=Down(0x43);mouseWindow.Clear();mousePackets=0;lastTick=clock.Elapsed.TotalSeconds;Write();status.Text="Enabled — C switches Mouse X: "+(firstPerson?"Yaw":"Roll")+". "+StopName+" disables.";
  }catch(Exception ex){Stop();retryAt=clock.Elapsed.TotalSeconds+2;status.Text=ex.Message;}
 }
 bool IsGame(IntPtr window){if(window==IntPtr.Zero)return false;if(window==inspectedWindow)return inspectedIsGame;inspectedWindow=window;inspectedIsGame=false;uint pid;Native.GetWindowThreadProcessId(window,out pid);try{using(var p=Process.GetProcessById((int)pid))inspectedIsGame=String.Equals(p.ProcessName,"WardogsClient-Win64-Shipping",StringComparison.OrdinalIgnoreCase);}catch{}return inspectedIsGame;}
 bool Down(int k){return (Native.GetAsyncKeyState(k)&0x8000)!=0;}
 void Tick(object sender,EventArgs e){
  bool en=Down((int)(Keys)Enum.Parse(typeof(Keys),EnableName)),st=Down((int)(Keys)Enum.Parse(typeof(Keys),StopName));
  bool stopPressed=st&&!stopWasDown,enablePressed=en&&!enableWasDown;stopWasDown=st;enableWasDown=en;
  if(stopPressed){enabled.Checked=false;return;}
  if(enablePressed){if(EnableName==StopName){status.Text="Choose different enable and stop keys.";return;}enabled.Checked=!enabled.Checked;}
  if(!enabled.Checked)return;
  IntPtr foreground=Native.GetForegroundWindow();
  if(active && foreground!=target){Stop();status.Text="Enabled — paused outside WARDOGS. Returns automatically.";}
  if(!active && IsGame(foreground) && clock.Elapsed.TotalSeconds>=retryAt)Start();
  if(!active)return;
  double now=clock.Elapsed.TotalSeconds,dt=Math.Min(.05,Math.Max(0,now-lastTick));lastTick=now;
  bool cameraDown=Down(0x43); if(cameraDown&&!cameraWasDown){firstPerson=!firstPerson;mouseWindow.ClearX();yaw=0;keyboardRoll=roll=0;} cameraWasDown=cameraDown;
  int r=(Down(0x44)?1:0)-(Down(0x41)?1:0);
  keyboardRoll=Motion.Approach(keyboardRoll,r,dt/(r==0?.15:(double)rollTime.Value));
  collective=Motion.Clamp(collective+((Down(0x20)?1:0)-(Down(0x10)?1:0))*dt/(double)collectTime.Value,0,1);
  double mx,my;mouseWindow.Read(now,out mx,out my);double gain=(double)mouse.Value/1000.0;
  double horizontal=Motion.Clamp(mx*gain,-1,1); Motion.MapHorizontal(firstPerson,horizontal*(invertYaw.Checked?-1:1),keyboardRoll,out yaw,out roll); pitch=Motion.Clamp(my*gain*(invertPitch.Checked?-1:1),-1,1);
  try{Write();}catch(Exception ex){Stop();status.Text=ex.Message;}
  meters.Text=String.Format("Mode {0}    Roll {1:+0;-0;0}%    Collective {2:0}%    Yaw/Pitch {3:+0;-0;0}/{4:+0;-0;0}%",firstPerson?"FIRST / YAW":"THIRD / ROLL",roll*100,collective*100,yaw*100,pitch*100)+(debug.Checked?"\nMouse movement packets received: "+mousePackets:"");
 }
 void Write(){int p=(Down(0x53)?1:0)-(Down(0x57)?1:0);Axis(0,yaw);Axis(1,p!=0?p:pitch);Axis(2,roll);Axis(3,collective*2-1);}
 void Axis(int i,double v){int value=min[i]+(int)Math.Round((Motion.Clamp(v,-1,1)+1)*.5*(max[i]-min[i]));if(!Native.SetAxis(value,1,axes[i]))throw new Exception("vJoy output failed. Check device connection.");}
 void Stop(){active=false;keyboardRoll=0;roll=yaw=pitch=0;cameraWasDown=false;mouseWindow.Clear();if(owned){try{Axis(0,0);Axis(1,0);Axis(2,0);Axis(3,collective*2-1);}catch{}finally{Native.RelinquishVJD(1);owned=false;}}status.Text="Disabled. Collective setting retained.";}
}
static class Program {
 [STAThread] static int Main(string[] args){
  if(args.Length>0&&args[0]=="--self-test"){
   double r=0;for(int i=0;i<10;i++)r=Motion.Approach(r,1,.01/.6);
   if(Math.Abs(r-1.0/6)>1e-8)return 1;
   for(int i=0;i<100;i++)r=Motion.Approach(r,1,.01/.6);if(r!=1)return 2;
   for(int i=0;i<15;i++)r=Motion.Approach(r,0,.01/.15);if(Math.Abs(r)>1e-8)return 3;
   double c=.5;for(int i=0;i<100;i++)c=Motion.Clamp(c+.01/5,0,1);if(Math.Abs(c-.7)>1e-8)return 4;
   if(Motion.Clamp(2,0,1)!=1||Motion.Clamp(-1,0,1)!=0)return 5;
   double ty,tr;Motion.MapHorizontal(false,.7,0,out ty,out tr);if(ty!=0||Math.Abs(tr-.7)>1e-8)return 10;
   Motion.MapHorizontal(true,.7,0,out ty,out tr);if(Math.Abs(ty-.7)>1e-8||tr!=0)return 11;
   Motion.MapHorizontal(false,.7,.5,out ty,out tr);if(ty!=0||tr!=1)return 12;
   Motion.MapHorizontal(true,.7,.5,out ty,out tr);if(Math.Abs(ty-.7)>1e-8||Math.Abs(tr-.5)>1e-8)return 13;
   var m=new MouseWindow();double x,y;for(int i=0;i<40;i++)m.Add(i*.001,1,-1);m.Add(.04,0,0);m.Read(.045,out x,out y);if(x!=40||y!=-40)return 6;
   var batch=new MouseWindow();batch.Add(.02,40,-40);double bx,by;batch.Read(.045,out bx,out by);if(bx!=x||by!=y)return 7;
   m.Read(.1,out x,out y);if(x!=0||y!=0)return 8;m.Add(.11,10,20);m.Clear();m.Read(.12,out x,out y);if(x!=0||y!=0)return 9;return 0;
  }
  if(Native.LoadLibrary(@"C:\Program Files\vJoy\x64\vJoyInterface.dll")==IntPtr.Zero){MessageBox.Show("Cannot load the installed 64-bit vJoy library.");return 10;}
  if(args.Length>0&&args[0]=="--probe") {Console.WriteLine("vJoy enabled: "+Native.vJoyEnabled()+"; Device 1 status: "+Native.GetVJDStatus(1));foreach(uint a in new uint[]{0x33,0x31,0x30,0x34})Console.WriteLine("Axis "+a+": "+Native.GetVJDAxisExist(1,a));return 0;}
  if(args.Length>0&&args[0]=="--device-test"){
   if(!Native.AcquireVJD(1))return 20;
   try{foreach(uint a in new uint[]{0x33,0x31,0x30,0x34}){int lo,hi;if(!Native.GetVJDAxisMin(1,a,out lo)||!Native.GetVJDAxisMax(1,a,out hi))return 21;if(!Native.SetAxis(lo+(hi-lo)/2,1,a))return 22;}Console.WriteLine("Acquired vJoy 1; all four axes accepted neutral output; released device.");}
   finally{Native.RelinquishVJD(1);}return 0;
  }
  bool first;using(var single=new Mutex(true,"Local\\CodexFlightControlsV7",out first)){if(!first){MessageBox.Show("Flight Controls v7 is already running. Use its existing window.");return 0;}Application.EnableVisualStyles();Application.Run(new FlightForm());}return 0;
 }
}


