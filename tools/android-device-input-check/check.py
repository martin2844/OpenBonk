#!/usr/bin/env python3
"""Exercise the real game activity with JVM Android/Unity fakes (no device required).

Set OPENBONK_JAVAC and OPENBONK_JAVA if javac/java are not on PATH.
This verifies event routing/state/lifecycle, not Android platform behavior.
"""
import os
from pathlib import Path
import subprocess
import tempfile

ROOT = Path(__file__).resolve().parents[2]
STUBS = {
'android/content/pm/PackageManager.java': '''package android.content.pm;
public class PackageManager { public static final String FEATURE_VULKAN_HARDWARE_VERSION="vulkan"; public boolean hasSystemFeature(String s){return false;} }''',
'android/os/Build.java': '''package android.os; public class Build { public static String MANUFACTURER="test", DEVICE="test"; public static class VERSION { public static int SDK_INT=35; } }''',
'android/os/Bundle.java': 'package android.os; public class Bundle {}',
'android/util/Log.java': 'package android.util; public class Log { public static int i(String a,String b){return 0;} }',
'android/view/accessibility/AccessibilityEvent.java': 'package android.view.accessibility; public class AccessibilityEvent { public static final int TYPE_WINDOW_CONTENT_CHANGED=1; }',
'android/view/accessibility/AccessibilityNodeProvider.java': 'package android.view.accessibility; public class AccessibilityNodeProvider {}',
'android/view/InputDevice.java': '''package android.view; public class InputDevice { public static final int SOURCE_KEYBOARD=0x101, SOURCE_JOYSTICK=0x1000010, SOURCE_GAMEPAD=0x401, SOURCE_DPAD=0x201;
 public MotionRange[] ranges=new MotionRange[17];
 public InputDevice(){ranges[11]=new MotionRange(-1,1);ranges[14]=new MotionRange(-1,1);}
 public MotionRange getMotionRange(int axis,int source){return ranges[axis];}
 public static class MotionRange {float min,max;public MotionRange(float a,float b){min=a;max=b;}public float getMin(){return min;}public float getMax(){return max;}}
}''',
'android/view/KeyEvent.java': '''package android.view;
public class KeyEvent {
 public static final int KEYCODE_DPAD_UP=19, KEYCODE_DPAD_DOWN=20, KEYCODE_DPAD_LEFT=21, KEYCODE_DPAD_RIGHT=22, ACTION_DOWN=0, ACTION_UP=1;
 public static final int KEYCODE_BUTTON_A=96, KEYCODE_BUTTON_B=97, KEYCODE_BUTTON_X=99, KEYCODE_BUTTON_Y=100, KEYCODE_BUTTON_L1=102, KEYCODE_BUTTON_R1=103, KEYCODE_BUTTON_L2=104, KEYCODE_BUTTON_R2=105;
 public static final int FLAG_SOFT_KEYBOARD=2;
 public int source=InputDevice.SOURCE_DPAD, code, action, repeat, id=1, flags; public boolean system;
 public int getFlags(){return flags;} public boolean isSystem(){return system;}
 public boolean isFromSource(int s){return (source&s)==s;}
 public int getRepeatCount(){return repeat;} public int getKeyCode(){return code;} public int getAction(){return action;} public int getDeviceId(){return id;}
}''',
'android/view/MotionEvent.java': '''package android.view;
public class MotionEvent {
 public static final int ACTION_MOVE=2, AXIS_X=0, AXIS_Y=1, AXIS_Z=11, AXIS_RX=12, AXIS_RY=13, AXIS_RZ=14, AXIS_HAT_X=15, AXIS_HAT_Y=16, BUTTON_SECONDARY=2;
 public int source=InputDevice.SOURCE_JOYSTICK, action=ACTION_MOVE, id=1, buttons;
 public InputDevice device=new InputDevice(); public InputDevice getDevice(){return device;}
 public float[] axes=new float[17]; public float x,y; public float[][] history=new float[0][];
 public boolean isFromSource(int s){return (source&s)==s;}
 public int getActionMasked(){return action;} public int getDeviceId(){return id;}
 public float getAxisValue(int a){return axes[a];} public float getX(){return x;} public float getY(){return y;}
 public int getHistorySize(){return history.length;} public float getHistoricalX(int i){return history[i][0];} public float getHistoricalY(int i){return history[i][1];}
 public int getButtonState(){return buttons;}
}''',
'android/hardware/input/InputManager.java': '''package android.hardware.input;
public class InputManager {
 public interface InputDeviceListener { void onInputDeviceAdded(int id); void onInputDeviceChanged(int id); void onInputDeviceRemoved(int id); }
 public InputDeviceListener listener;
 public void registerInputDeviceListener(InputDeviceListener l,Object h){listener=l;}
 public void unregisterInputDeviceListener(InputDeviceListener l){listener=null;}
}''',
'com/unity3d/player/UnityPlayerGameActivity.java': '''package com.unity3d.player;
import android.os.Bundle; import android.view.*; import android.view.accessibility.*;
import android.content.pm.PackageManager; import android.hardware.input.InputManager;
public class UnityPlayerGameActivity {
 public static final String INPUT_SERVICE="input";
 public InputEnabledSurfaceView mSurfaceView; public InputManager manager=new InputManager();
 public boolean focus=true; public int motions,keys,keyDowns,keyUps,viewKeys;
 protected void onCreate(Bundle b){mSurfaceView=createSurfaceView();mSurfaceView.setOnCapturedPointerListener((v,e)->true);}
 protected void onPause(){} protected void onDestroy(){}
 protected String updateUnityCommandLineArguments(String s){return s;}
 protected InputEnabledSurfaceView createSurfaceView(){return new InputEnabledSurfaceView(this);}
 public Object getSystemService(String s){return manager;} public PackageManager getPackageManager(){return new PackageManager();}
 public void runOnUiThread(Runnable r){r.run();} public boolean hasWindowFocus(){return focus;}
 public boolean isFinishing(){return false;} public boolean isDestroyed(){return false;}
 public void onWindowFocusChanged(boolean b){focus=b;}
 public boolean dispatchGenericMotionEvent(MotionEvent e){motions++;return false;}
 public boolean dispatchKeyEvent(KeyEvent e){
  viewKeys++;
  if(mSurfaceView.focused && e.getAction()==KeyEvent.ACTION_UP)return true;
  return e.getAction()==KeyEvent.ACTION_DOWN?onKeyDown(e.getKeyCode(),e):onKeyUp(e.getKeyCode(),e);
 }
 public boolean onKeyDown(int code,KeyEvent e){keys++;keyDowns++;return true;}
 public boolean onKeyUp(int code,KeyEvent e){keys++;keyUps++;return true;}
 public static class InputEnabledSurfaceView {
  public int requests,releases; public boolean captured,focused,focusable;
  public void setFocusableInTouchMode(boolean value){focusable=value;}
  public boolean requestFocus(){focused=focusable;return focused;} public boolean hasFocus(){return focused;}
  public interface CaptureListener { boolean onCaptured(InputEnabledSurfaceView view,MotionEvent event); }
  private CaptureListener captureListener;
  public void setOnCapturedPointerListener(CaptureListener listener){captureListener=listener;}
  public boolean dispatchCapturedPointerEvent(MotionEvent event){if(!focused)return false;return captureListener!=null && captureListener.onCaptured(this,event) || onCapturedPointerEvent(event);}
  public InputEnabledSurfaceView(UnityPlayerGameActivity a){}
  public void requestPointerCapture(){requests++;captured=true;onPointerCaptureChange(true);}
  public void releasePointerCapture(){releases++;captured=false;onPointerCaptureChange(false);}
  public void onPointerCaptureChange(boolean b){} public boolean onCapturedPointerEvent(MotionEvent e){return false;}
  public AccessibilityNodeProvider getAccessibilityNodeProvider(){return null;}
  public boolean dispatchHoverEvent(MotionEvent e){return false;}
  public void sendAccessibilityEvent(int e){}
 }
}''',
'com/megabonk/launcher/InputCheck.java': '''package com.megabonk.launcher;
import android.view.*; import android.os.Bundle;
public class InputCheck {
 static int checks;
 static void check(boolean b,String why){checks++;if(!b)throw new AssertionError(why);}
 static void near(float a,float b,String why){check(Math.abs(a-b)<.0001,why);}
 public static void main(String[] args){
  OpenBonkGameActivity a=new OpenBonkGameActivity(); a.onCreate(new Bundle());
  int revision=a.getOpenBonkControllerRevision();a.manager.listener.onInputDeviceRemoved(99);check(a.getOpenBonkControllerRevision()!=revision,"disconnect invalidates rules even without prior axis motion");
  revision=a.getOpenBonkControllerRevision();a.onPause();check(a.getOpenBonkControllerRevision()!=revision,"pause invalidates controller rules");
  MotionEvent e=new MotionEvent(); e.axes[0]=.6f;e.axes[1]=-.8f;e.axes[15]=-1;e.axes[16]=1;
  check(!a.dispatchGenericMotionEvent(e),"forward event to Unity");
  float[] s=a.pollOpenBonkInput();near(s[0],.6f,"stick x");near(s[1],.8f,"stick y inverted");near(s[2],-1,"hat x");near(s[3],-1,"hat y inverted");
  e.source=0x1002;e.axes[0]=999;a.dispatchGenericMotionEvent(e);near(a.pollOpenBonkInput()[0],.6f,"ignore touch coordinates");
  e.source=InputDevice.SOURCE_JOYSTICK;e.axes=new float[17];a.dispatchGenericMotionEvent(e);
  KeyEvent k=new KeyEvent();k.code=KeyEvent.KEYCODE_DPAD_UP;a.dispatchKeyEvent(k);near(a.pollOpenBonkInput()[3],1,"key dpad up");
  k.code=KeyEvent.KEYCODE_DPAD_DOWN;a.dispatchKeyEvent(k);near(a.pollOpenBonkInput()[3],0,"opposite directions cancel");
  k.action=KeyEvent.ACTION_UP;a.dispatchKeyEvent(k);near(a.pollOpenBonkInput()[3],1,"release opposite direction");
  a.manager.listener.onInputDeviceRemoved(99);near(a.pollOpenBonkInput()[3],1,"unrelated device removal");
  a.manager.listener.onInputDeviceRemoved(1);near(a.pollOpenBonkInput()[3],0,"disconnect clears input");
  e.axes[0]=1;a.dispatchGenericMotionEvent(e);a.onWindowFocusChanged(false);near(a.pollOpenBonkInput()[0],0,"focus clears stick");
  a.setOpenBonkPointerCapture(true);check(a.mSurfaceView.requests==0,"cannot capture unfocused");
  a.onWindowFocusChanged(true);check(a.mSurfaceView.requests==1,"capture on regain focus");
  a.setOpenBonkPointerCapture(true);check(a.mSurfaceView.requests==1,"avoid repeated capture requests");
  MotionEvent mouse=new MotionEvent();mouse.x=10;mouse.y=-3;mouse.history=new float[][]{{2,1},{4,-2}};mouse.buttons=2;
  check(a.mSurfaceView.dispatchCapturedPointerEvent(mouse),"captured event consumed");
  s=a.pollOpenBonkInput();near(s[4],16,"sum mouse history x");near(s[5],-4,"sum mouse history y");near(s[6],1,"capture flag");near(s[7],1,"right mouse held");
  s=a.pollOpenBonkInput();near(s[4],0,"consume delta exactly once");near(s[7],1,"button persists between polls");
  mouse.buttons=0;mouse.action=12;a.mSurfaceView.dispatchCapturedPointerEvent(mouse);s=a.pollOpenBonkInput();near(s[4],0,"button event does not replay delta");near(s[7],0,"right mouse release");
  a.setOpenBonkPointerCapture(false);near(a.pollOpenBonkInput()[6],0,"menu releases capture");
  check(!a.mSurfaceView.dispatchCapturedPointerEvent(mouse),"ignore captured events after release");
  a.setOpenBonkPointerCapture(true);a.onPause();near(a.pollOpenBonkInput()[6],0,"pause releases capture");
  a.onDestroy();check(a.manager.listener==null,"unregister device listener");
  check(a.motions==4 && a.keys==3,"all events forwarded to Unity");
  a=new OpenBonkGameActivity();a.onCreate(new Bundle());
  k.source=InputDevice.SOURCE_GAMEPAD;k.code=KeyEvent.KEYCODE_BUTTON_R1;k.action=KeyEvent.ACTION_DOWN;
  a.dispatchKeyEvent(k);check(a.getOpenBonkControllerButtons()==32,"RB native press");
  k.action=KeyEvent.ACTION_UP;a.dispatchKeyEvent(k);check(a.getOpenBonkControllerButtons()==0,"RB native release");
  k.action=KeyEvent.ACTION_DOWN;a.dispatchKeyEvent(k);a.onWindowFocusChanged(false);check(a.getOpenBonkControllerButtons()==0,"focus clears native buttons");
  k.repeat=1;a.dispatchKeyEvent(k);check(a.getOpenBonkControllerButtons()==0,"auto-repeat cannot restart held button after focus loss");k.repeat=0;
  a.dispatchKeyEvent(k);a.onPause();check(a.getOpenBonkControllerButtons()==0,"pause clears native buttons");
  a.dispatchKeyEvent(k);a.manager.listener.onInputDeviceRemoved(1);check(a.getOpenBonkControllerButtons()==0,"disconnect clears native buttons");
  a.onWindowFocusChanged(true);a.setOpenBonkPointerCapture(true);
  int downs=a.keyDowns,ups=a.keyUps,views=a.viewKeys;
  for(int n=0;n<3;n++){k.action=KeyEvent.ACTION_DOWN;a.dispatchKeyEvent(k);k.action=KeyEvent.ACTION_UP;a.dispatchKeyEvent(k);}
  check(a.keyDowns-downs==3 && a.keyUps-ups==3,"focused surface forwards every controller edge exactly once");
  check(a.viewKeys==views,"controller releases bypass consuming view dispatch");
  k.source=InputDevice.SOURCE_KEYBOARD;
  for(boolean captured:new boolean[]{true,false}){
   a.setOpenBonkPointerCapture(captured);
   for(int code:new int[]{51,29,47,32,111,19,20,21,22,62}){
    k.code=code;downs=a.keyDowns;ups=a.keyUps;views=a.viewKeys;
    for(int n=0;n<3;n++){
     k.action=KeyEvent.ACTION_DOWN;k.repeat=0;a.dispatchKeyEvent(k);
     k.repeat=1;a.dispatchKeyEvent(k);
     k.action=KeyEvent.ACTION_UP;k.repeat=0;a.dispatchKeyEvent(k);
    }
    check(a.keyDowns-downs==6 && a.keyUps-ups==3,"keyboard edges/repeats forwarded exactly once: "+code+" capture="+captured);
    check(a.viewKeys==views,"focused surface cannot consume keyboard edges");
   }
  }
  near(a.pollOpenBonkInput()[3],0,"keyboard arrows do not enter controller D-pad state");
  check(a.getOpenBonkControllerButtons()==0,"keyboard cannot activate controller rules");
  views=a.viewKeys;k.system=true;k.code=24;k.action=KeyEvent.ACTION_DOWN;a.dispatchKeyEvent(k);
  check(a.viewKeys==views+1,"system volume key retains Android dispatch");k.system=false;
  views=a.viewKeys;k.flags=KeyEvent.FLAG_SOFT_KEYBOARD;a.dispatchKeyEvent(k);
  check(a.viewKeys==views+1,"IME events retain view dispatch");k.flags=0;
  views=a.viewKeys;k.action=2;a.dispatchKeyEvent(k);
  check(a.viewKeys==views+1,"ACTION_MULTIPLE retains view dispatch");k.action=0;
  views=a.viewKeys;a.mSurfaceView.focused=false;a.dispatchKeyEvent(k);
  check(a.viewKeys==views+1,"keyboard retains view dispatch when game surface does not own focus");
  views=a.viewKeys;k.source=0;a.mSurfaceView.focused=true;a.dispatchKeyEvent(k);
  check(a.viewKeys==views+1,"unknown sources retain view dispatch");
  a=new OpenBonkGameActivity();a.onCreate(new Bundle());e=new MotionEvent();
  check(a.pollOpenBonkInput().length==12,"native snapshot includes right stick and availability");
  near(a.pollOpenBonkInput()[10],0,"no axes before first joystick event");
  e.axes[11]=.8f;e.axes[14]=-.6f;a.dispatchGenericMotionEvent(e);
  s=a.pollOpenBonkInput();near(s[8],.8f,"right stick X");near(s[9],-.6f,"right stick Y retains camera convention");near(s[10],1,"native axes available");
  s=a.pollOpenBonkInput();near(s[8],.8f,"held look persists between samples");
  e.axes[11]=e.axes[14]=0;a.dispatchGenericMotionEvent(e);s=a.pollOpenBonkInput();near(s[8],0,"look X release");near(s[9],0,"look Y release");near(s[10],1,"neutral native sample remains authoritative");
  e.axes[11]=1;a.dispatchGenericMotionEvent(e);a.manager.listener.onInputDeviceRemoved(99);near(a.pollOpenBonkInput()[8],1,"unrelated device does not clear look");
  a.manager.listener.onInputDeviceRemoved(1);s=a.pollOpenBonkInput();near(s[8],0,"disconnect clears look");near(s[10],0,"disconnect clears availability");
  a.dispatchGenericMotionEvent(e);a.onWindowFocusChanged(false);near(a.pollOpenBonkInput()[8],0,"focus loss clears look");
  a.onWindowFocusChanged(true);a.dispatchGenericMotionEvent(e);a.onPause();near(a.pollOpenBonkInput()[8],0,"pause clears look");
  a.dispatchGenericMotionEvent(e);e.id=2;e.axes[11]=0;a.dispatchGenericMotionEvent(e);near(a.pollOpenBonkInput()[8],0,"replacement controller cannot inherit look");
  e.source=0x2002;e.axes[11]=1;a.dispatchGenericMotionEvent(e);near(a.pollOpenBonkInput()[8],0,"mouse cannot change controller look");
  e.source=InputDevice.SOURCE_JOYSTICK;e.device.ranges[11]=new InputDevice.MotionRange(0,1);e.device.ranges[14]=new InputDevice.MotionRange(0,1);
  a.dispatchGenericMotionEvent(e);s=a.pollOpenBonkInput();near(s[8],0,"trigger axes cannot turn camera");near(s[11],0,"unknown right stick retains Unity fallback");
  e.device.ranges[12]=new InputDevice.MotionRange(-1,1);e.device.ranges[13]=new InputDevice.MotionRange(-1,1);e.axes[12]=-.7f;e.axes[13]=.4f;
  a.dispatchGenericMotionEvent(e);s=a.pollOpenBonkInput();near(s[8],-.7f,"RX variant right stick");near(s[9],.4f,"RY variant right stick");near(s[11],1,"RX/RY native availability");
  e.device.ranges[11]=new InputDevice.MotionRange(-1,1);e.device.ranges[14]=new InputDevice.MotionRange(-1,1);e.axes[11]=.3f;
  a.dispatchGenericMotionEvent(e);near(a.pollOpenBonkInput()[8],.3f,"standard pair takes precedence");
  e.device=null;a.dispatchGenericMotionEvent(e);near(a.pollOpenBonkInput()[11],0,"missing device safely retains Unity look fallback");
  System.out.println("Android input lifecycle: "+checks+" checks passed");
 }
}'''
}

def main():
    with tempfile.TemporaryDirectory(prefix='openbonk-input-check-') as tmp:
        out = Path(tmp)
        sources = []
        for name, content in STUBS.items():
            path = out / name
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_text(content)
            sources.append(str(path))
        sources.append(str(ROOT / 'unity/OpenBonk/Assets/AndroidSplitLauncher/OpenBonkGameActivity.java'))
        subprocess.run([os.environ.get('OPENBONK_JAVAC', 'javac'), '-d', str(out), *sources], check=True)
        subprocess.run([os.environ.get('OPENBONK_JAVA', 'java'), '-cp', str(out), 'com.megabonk.launcher.InputCheck'], check=True)

if __name__ == '__main__':
    main()
