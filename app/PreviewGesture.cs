using System;
internal sealed class PreviewGesture {
    double x,y;
    public bool Panning { get; private set; }
    public void Begin(double startX,double startY){x=startX;y=startY;Panning=false;}
    public bool Move(double currentX,double currentY){if(Math.Abs(currentX-x)>=6||Math.Abs(currentY-y)>=6)Panning=true;return Panning;}
    public bool IsClick(double endX,double endY)=>!Move(endX,endY);
}
