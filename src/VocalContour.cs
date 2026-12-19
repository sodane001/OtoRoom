using static System.Math;
namespace OtoRoom;

// Shape a musical line *between* consonants. Relative height in the singer's
// local register matters more than the absolute MIDI number. A single long
// vowel can span several notes, but gets only one breath contour.
internal readonly record struct VocalContour(short Entrance,short Center,short Exit,bool Leads,bool Resolves)
{
    internal double Pressure(double progress)
    {
        // Zero slope at the junctions keeps the effort continuous through
        // changes of note length, and through a change in musical metre.
        double p=progress<.44?Entrance+(Center-Entrance)*VoiceCurve.Ease(progress/.44):
            Center+(Exit-Center)*VoiceCurve.Ease((progress-.44)/.56);
        return p*.01;
    }
    internal static void Shape(Note[] notes,VocalPhrasing[] phrases,int begin,int end,bool leads,bool resolves)
    {
        if(end-begin<2&&!leads&&!resolves)return;
        var firsts=new List<int>();
        for(int i=begin;i<=end;i++)
            if(i==begin||!VocalPhrasing.Tie(notes[i]))firsts.Add(i);
        int count=firsts.Count;
        if(count<3&&!leads&&!resolves)return;
        var centers=new short[count];
        for(int j=0;j<count;j++){
            int i=firsts[j];
            double total=0,pitch=0;
            for(int k=Max(0,j-4);k<=Min(count-1,j+4);k++){
                if(k==j)continue;
                var p=firsts[k];
                double weight=(5-Abs(j-k))*Clamp(Sqrt(phrases[p].Duration/.36),.55,1.37);
                total+=weight;pitch+=weight*notes[p].Pitch;
            }
            double relative=total>0?notes[i].Pitch-pitch/total:0;
            var phr=phrases[i];
            double peak=57*Tanh(relative/4.6);
            double impulse=.31*phr.Gesture.Stress;
            // Give the summit of a line room, but do not amplify accents
            // twice if a performer already wrote a strong velocity change.
            double retain=1-.48*VoiceCurve.Ease((Abs(notes[i].Velocity-91)-9)/26d);
            double emphasis=(peak+impulse)*retain;
            if(phr.Duration<.2)emphasis-=8;
            if(j>0&&j<count-1&&phr.Repeated)emphasis-=6;
            if(j==0&&leads)emphasis+=9;
            if(j==count-1&&resolves)emphasis-=13;
            centers[j]=(short)Clamp(Round(emphasis),-85,90);
        }
        short Mid(int j)=>(short)Round((centers[j]+centers[j+1])*.5);
        for(int j=0;j<count;j++){
            int start=firsts[j],stop=j==count-1?end+1:firsts[j+1];
            var contour=new VocalContour(
                j>0?Mid(j-1):(short)(leads?-39:-12),centers[j],
                j+1<count?Mid(j):(short)(resolves?-75:-21),
                leads&&j==0,resolves&&j==count-1);
            for(int i=start;i<stop;i++)phrases[i]=phrases[i] with{Envelope=contour};
        }
    }
}

internal readonly partial record struct VoiceCurve
{
    double LineLevel(double progress)
    {
        var line=Phrase.Envelope;
        if(line==default)return 0;
        double drive=Style switch{
            VoiceStyle.Emotional=>.206,VoiceStyle.Wistful=>.189,VoiceStyle.Happy=>.158,
            VoiceStyle.Soft or VoiceStyle.Sad=>.115,VoiceStyle.Whisper=>.084,VoiceStyle.Angry=>.092,_=>.136
        };
        return drive*line.Pressure(progress);
    }
    double LinePitch(double age,double span)
    {
        var line=Phrase.Envelope;
        if(line==default)return 0;
        double u=Clamp(age/span,0,1);
        double accent=line.Pressure(u);
        double pressure=accent*(Style==VoiceStyle.Emotional?8.6:5.3);
        // A comma bends the last vowel down a little. Keep the connected
        // recording and the duration intact: this is not a generated rest.
        if(line.Resolves)pressure-=(Style==VoiceStyle.Happy?3:12)*Ease((u-.57)/.43);
        if(line.Leads)pressure-=8*(1-Ease(age/.073));
        return pressure*Ease((span-.08)/.22);
    }
}
