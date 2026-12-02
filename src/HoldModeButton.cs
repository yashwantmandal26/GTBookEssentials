using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace GTBook {
    // Resolve a physical press once. WinForms may raise Click before MouseUp,
    // and release capture before either event; neither may turn a hold into a tap.
    public class HoldModeButton : RaisedButton {
        readonly PerformanceHoldGesture gesture=new PerformanceHoldGesture();
        readonly Timer timer=new Timer { Interval=25 };
        readonly Stopwatch clock=Stopwatch.StartNew();
        internal Func<long> Milliseconds;
        bool pointerSequence,keySequence,releasing;
        public Func<bool> CanStart=()=>true;
        public event EventHandler TurboRequested;
        public HoldModeButton(){Milliseconds=()=>clock.ElapsedMilliseconds;timer.Tick+=(s,e)=>PollHold();}
        void Begin(){gesture.Cancel();HoldProgress=0;if(Enabled&&CanStart()){gesture.Begin(Milliseconds());timer.Start();}}
        void Cancel(){timer.Stop();gesture.Cancel();HoldProgress=0;}
        internal void PollHold(){
            HoldProgress=gesture.Progress(Milliseconds());
            if(gesture.Poll(Milliseconds())){timer.Stop();HoldProgress=0;RequestTurbo();}
        }
        void RequestTurbo(){if(TurboRequested!=null)TurboRequested(this,EventArgs.Empty);}
        void Complete(bool inside){
            int mode=inside?gesture.Release(Milliseconds()):-1;
            Cancel();
            if(mode==3)RequestTurbo();else if(mode==2)base.OnClick(EventArgs.Empty);
        }
        protected override void OnClick(EventArgs e){if(!pointerSequence&&!keySequence)base.OnClick(e);}
        protected override void OnMouseDown(MouseEventArgs e){
            if(e.Button==MouseButtons.Left){pointerSequence=true;Begin();}
            base.OnMouseDown(e);
        }
        protected override void OnMouseMove(MouseEventArgs e){
            if(pointerSequence&&!ClientRectangle.Contains(e.Location))Cancel();
            base.OnMouseMove(e);
        }
        protected override void OnMouseUp(MouseEventArgs e){
            if(e.Button==MouseButtons.Left&&pointerSequence){
                try{Complete(ClientRectangle.Contains(e.Location));base.OnMouseUp(e);}finally{pointerSequence=false;}return;
            }
            base.OnMouseUp(e);
        }
        protected override void WndProc(ref Message message){
            bool previous=releasing;
            if(message.Msg==0x202||message.Msg==0x101)releasing=true;
            try{base.WndProc(ref message);}finally{releasing=previous;}
        }
        protected override void OnMouseCaptureChanged(EventArgs e){
            if(!Capture&&!releasing){Cancel();pointerSequence=false;}
            base.OnMouseCaptureChanged(e);
        }
        protected override void OnKeyDown(KeyEventArgs e){
            if(e.KeyCode==Keys.Space&&!keySequence&&!e.Modifiers.HasFlag(Keys.Control)&&!e.Alt){keySequence=true;Begin();}
            base.OnKeyDown(e);
        }
        protected override void OnKeyUp(KeyEventArgs e){
            if(e.KeyCode==Keys.Space&&keySequence){
                // Keep native Click suppressed until ButtonBase finishes handling key-up.
                Complete(true);try{base.OnKeyUp(e);}finally{keySequence=false;}return;
            }
            base.OnKeyUp(e);
        }
        protected override void OnLostFocus(EventArgs e){Cancel();keySequence=false;base.OnLostFocus(e);}
        protected override void OnEnabledChanged(EventArgs e){if(!Enabled){Cancel();pointerSequence=keySequence=false;}base.OnEnabledChanged(e);}
        protected override void Dispose(bool disposing){if(disposing)timer.Dispose();base.Dispose(disposing);}
    }
}
