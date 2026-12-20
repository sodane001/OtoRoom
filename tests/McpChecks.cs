using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.IO;
using OtoRoom;
using static ExtendedChecks;

static class McpChecks
{
    public static async Task Run(Studio s,Action<string> layout,string sdk=null)
    {
        var parent=Path.GetFullPath("checks/Mcp-"+Guid.NewGuid().ToString("N")[..9]);
        Directory.CreateDirectory(parent);
        s.New();
        var work=ProjectFolder.Create(ProjectFolder.Location(parent,"AIの曲",true),s.Song);
        s.AdoptCopy(work);
        var folder=work.ExportDirectory;
        File.Copy("tests/fixtures/Stereo24.wav",Path.Combine(folder,"Input.wav"));
        var voice=TestVoice();
        s.Workspace.Activate("mcp");layout("Connect");
        s.SetConnection(true,false);
        var settings=JsonNode.Parse(s.ConnectionConfig())["mcpServers"]["otoroom"];
        var setup=new ProcessStartInfo(settings["command"].GetValue<string>(),"--mcp"){
            CreateNoWindow=true,UseShellExecute=false,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
            StandardInputEncoding=new UTF8Encoding(false),StandardOutputEncoding=new UTF8Encoding(false)
        };
        setup.Environment["OTOROOM_MCP_KEY"]=settings["env"]["OTOROOM_MCP_KEY"].GetValue<string>();
        using var client=Process.Start(setup);
        int number=0;
        async Task<JsonNode> Send(string method,object input,bool error=false){
            var line=JsonSerializer.Serialize(new{jsonrpc="2.0",id=++number,method,@params=input});
            await client.StandardInput.WriteLineAsync(line);
            string reply=await client.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(20));
            if(reply==null)throw new Exception("MCP bridge closed "+(client.HasExited?client.ExitCode:-1));
            var rpc=JsonNode.Parse(reply);
            if(rpc["id"].GetValue<int>()!=number||(rpc["error"]!=null)!=error)throw new Exception("MCP invalid "+reply[..Math.Min(300,reply.Length)]);
            return error?rpc["error"]:rpc["result"];
        }
        async Task<JsonNode> Call(string name,object args,bool denied=false){
            var result=await Send("tools/call",new{name="otoroom_"+name,arguments=args});
            if(result["isError"].GetValue<bool>()!=denied)throw new Exception(name+" "+result["content"][0]["text"]);
            Console.WriteLine("OK   MCP "+name+(denied?" denied":""));
            return result["structuredContent"];
        }
        try{
            var start=await Send("initialize",new{protocolVersion="2025-11-25",capabilities=new{},clientInfo=new{name="local-test",version="1"}});
            Check(start["protocolVersion"].ToString()=="2025-11-25"&&start["serverInfo"]["name"].ToString()=="OtoRoom","WinExe stdio initialize");
            await client.StandardInput.WriteLineAsync("""{"jsonrpc":"2.0","method":"notifications/initialized"}""");
            var tools=await Send("tools/list",new{});
            Check(tools["tools"].AsArray().Count>=16,"MCP named tools and schema");
            var discover=await Send("server/discover",new{_meta=new Dictionary<string,object>{{"io.modelcontextprotocol/protocolVersion","2026-07-28"},{"io.modelcontextprotocol/clientInfo",new{name="test",version="1"}},{"io.modelcontextprotocol/clientCapabilities",new{}}}});
            Check(discover["resultType"].ToString()=="complete"&&discover["_meta"]["io.modelcontextprotocol/serverInfo"]!=null,"stateless MCP discovery");
            var versionError=await Send("tools/list",new{_meta=new Dictionary<string,string>{{"io.modelcontextprotocol/protocolVersion","1900-01-01"}}},true);
            Check(versionError["code"].GetValue<int>()==-32022,"unsupported version rejected");
            await Call("state",new{});
            await Call("track",new{action="delete"},true);
            await Call("song",new{bpm=199},true);
            await Call("compose",new{action="memo",lyrics="test"},true);
            await Call("tempo",new{action="set",tick=33,bpm=191},true);
            await Call("visualizer",new{title="test"},true);
            await Call("shelf",new{action="save",kind="master",name="readonly"},true);
            Check(s.Song.Changes.Count==0&&s.Song.Visuals==null&&!PresetFiles.List().Any(),"read-only new tools blocked");
            Check(s.Song.LyricMemo=="","read-only cannot overwrite lyrics");
            Check(s.Song.Bpm!=199,"read-only does not mutate");
            s.SetConnection(true,true);
            await Call("file",new{action="list"},true);
            s.SetConnection(true,true,folder);
            await Call("file",new{action="saveCurrent"},true);
            await Call("command",new{id="lyricOut"},true);
            await Call("command",new{id="new"},true);
            await Call("command",new{id="vstFolder"},true);
            await Call("window",new{action="hide",id="mcp"},true);
            await Call("file",new{action="save",name="../Outside.otoroom"},true);
            await Call("file",new{action="wav",name="Input.wav"},true);
            await Call("file",new{action="save",name="bad.exe"},true);
            await Call("song",new{bpm=136,numerator=7,denominator=8,bars=8});
            await Call("track",new{action="edit",name="作曲テスト",color="#41AF72",pan=-72});
            await Call("item",new{action="add",sound=255,length=96,tick=0});
            Check(s.Item.Sound==255&&s.Item.Instrument=="ポンピングパッド","assign last synth by MCP");
            await Call("compose",new{action="synth",wave=4,blend=36,filter=1,cutoff=1800,volume=-4,attack=23});
            await Call("compose",new{action="synth",wave=5,cutoff=19001},true);
            var tone=await Call("state",new{section="synth"});
            Check(tone["wave"].GetValue<int>()==4&&tone["attack"].GetValue<int>()==23&&s.Item.Tone.Cutoff==1800,"read synth patch and reject out-of-range batch");
            var beats=await Call("catalog",new{type="beats"});
            int before=s.Song.Tracks.Count;
            Check(beats["entries"].AsArray().Count==16,"MCP beat catalog");
            await Call("compose",new{action="beat",kit=256,preset=3,tick=60,bars=2,swing=58,separate=true});
            Check(s.Song.Tracks.Count==before+1&&s.Item.Sound==256&&s.Item.From==60&&s.Item.End==60+2*s.Song.Bar&&s.Item.BeatGrid.Swing==58,"MCP beat placement in compound meter");
            await Call("compose",new{action="beat",kit=0,preset=4,bars=2},true);
            await Call("compose",new{action="beat",kit=260,preset=45},true);
            await Call("compose",new{action="beat",kit=260,step=14},true);
            await Call("command",new{id="undo"});
            Check(s.Song.Tracks.Count==before&&s.Item.Sound==255,"beat command undo keeps previous synth in focus");
            var chords=await Call("catalog",new{type="chords"});
            var patterns=await Call("catalog",new{type="arpeggios"});
            Check(chords["entries"].AsArray().Count==24&&patterns["entries"].AsArray().Count==7,"chord and arpeggio catalog");
            await Call("compose",new{action="chord",pitch=60,chordType=3,inversion=1,length=96,tick=0});
            await Call("compose",new{action="arpeggio",pitch=60,chordType=1,length=192,step=24,gate=80,order=1,swing=50,tick=96});
            Check(s.Item.Notes.Count==12&&s.Item.Notes[0].Pitch==64&&s.Item.Notes[4].Pitch==67&&s.Item.Notes[5].Tick==128,"MCP chord and timed arpeggio placement");
            await Call("compose",new{action="arpeggio",pitch=60,step=35},true);
            for(int ii=0;ii<3;ii++)await Call("command",new{id="undo"});
            Check(s.Item.Notes.Count==0&&s.Item.Tone==null,"undo new composer operations");
            await Call("command",new{id="undo"});
            await Call("item",new{action="add",sound=74,length=336,tick=0,name="篠笛"});
            await Call("notes",new{action="add",notes=new[]{new{tick=0,pitch=72,length=96},new{tick=96,pitch=76,length=72}}});
            await Call("notes",new{action="add",notes=new[]{new{tick=0,pitch=72},new{tick=120,pitch=256}}},true);
            Check(s.Item.Notes.Count==2,"invalid note batch atomic");
            await Call("effect",new{action="add",key="delay",mix=39});
            await Call("effect",new{action="edit",effect=0,mix=75});
            await Call("command",new{id="undo"});
            Check(s.Item.Effects.Single().Mix==39,"remote effect undo");
            await Call("effect",new{action="recipe",effect=0,choice=1});
            Check(EffectPresets.Pair("delay").Item2.Setting.Matches(s.Chain[0]),"factory effect preset via MCP");
            await Call("command",new{id="undo"});
            await Call("notes",new{action="transpose",indices=new[]{0},delta=2});
            await Call("notes",new{action="edit",notes=new[]{new{index=0,velocity=117}}});
            var state=await Call("state",new{section="notes"});
            Check(state["entries"][0]["velocity"].GetValue<int>()==117,"read back live edit");
            Check(await s.RegisterVst(["build/native/RoomKeys.vst3","build/native/RoomTrim.vst3"])==3,"register local samples before MCP use");
            var plugins=await Call("catalog",new{type="vst"});
            string IdOf(string key)=>plugins["entries"].AsArray().Single(v=>v["name"].ToString()==key)["id"].ToString();
            await Call("plugin",new{action="attach",id=IdOf("Room Keys")});
            await Call("plugin",new{action="parameter",parameter=101,value=.735});
            var param=await Call("state",new{section="parameters"});
            Check(Math.Abs(param["entries"][0]["value"].GetValue<double>()-.735)<.001,"instrument parameter readback over MCP");
            await Call("plugin",new{action="attach",id=IdOf("Room Trim")});
            await Call("plugin",new{action="parameter",effect=1,parameter=102,value=.23});
            var trim=await Call("state",new{section="parameters",effect=1});
            Check(Math.Abs(trim["entries"][1]["value"].GetValue<double>()-.23)<.001,"effect parameter readback over MCP");
            await Call("plugin",new{action="remove",effect=1});
            await Call("plugin",new{action="remove"});
            Check(s.Item.Generator==null&&s.Chain.Single().Kind=="delay","remove instrument and effect independently");
            await Call("transport",new{action="seek",tick=96});
            await Call("transport",new{action="play"});
            await Call("transport",new{action="pause"});
            await Call("item",new{action="add",type="voice",singer=voice.Ref.Id,tick=24});
            await Call("notes",new{action="add",notes=new[]{new{tick=24,pitch=66,length=72},new{tick=96,pitch=68,length=72}}});
            await Call("compose",new{action="lyrics",lyrics="み く"});
            Check(s.Item.Notes[1].Lyric=="く","MCP singing editor");
            await Call("compose",new{action="memo",lyrics="メモ♪"});
            await Call("compose",new{action="setMarker",tick=127,name="Aメロ"});
            await Call("compose",new{action="jumpMarker",marker=0});
            Check(s.PositionTick==127&&(await Call("state",new{section="markers"}))["entries"][0]["name"].ToString()=="Aメロ","MCP timestamp and jump");
            await Call("compose",new{action="deleteMarker",marker=0});
            await Call("compose",new{action="batchLyrics",scope="item",mode="same",lyrics="あ"});
            Check(s.Item.Notes.All(n=>n.Lyric=="あ")&&(await Call("state",new{section="memo"}))["lyrics"].ToString()=="メモ♪","MCP keeps memo and vocal lyrics separate");
            await Call("command",new{id="undo"});
            await Call("notes",new{action="edit",notes=new[]{new{index=1,voiceStyle="strong",expression=118,power=120,slide=-20,fall=36,attackMs=107,vibrato=22,vibratoStart=49,rateTenths=57,pitchPoints=new[]{new{at=365,cents=32},new{at=815,cents=-37}}}}});
            var tuned=(await Call("state",new{section="notes"}))["entries"][1];
            Check(tuned["voiceStyle"].ToString()=="strong"&&tuned["power"].GetValue<int>()==120&&s.Item.Notes[1].Delivery==VocalDelivery.Strong,"MCP note-local voice directions");
            await Call("notes",new{action="edit",notes=new[]{new{index=1,power=1}}},true);
            Check(s.Item.Notes[1].Delivery.Power==120,"invalid power leaves the note intact");
            Check(tuned["vibratoStart"].GetValue<int>()==49&&tuned["pitchPoints"][1]["cents"].GetValue<int>()==-37&&s.Item.Notes[1].Tune.RateTenths==57,"MCP reads back custom UTAU tuning");
            await Call("notes",new{action="edit",notes=new[]{new{index=1,pitchPoints=new[]{new{at=500,cents=10},new{at=499,cents=10}}}}},true);
            Check(s.Item.Notes[1].Tune.Pitch.Points.Count==2,"invalid point order does not change the song");
            await Call("notes",new{action="edit",notes=new[]{new{index=1,resetTuning=true}}});
            Check(s.Item.Notes[1].Delivery==VocalDelivery.Strong,"manual tuning reset does not erase delivery");
            await Call("notes",new{action="edit",notes=new[]{new{index=1,clearDelivery=true}}});
            Check(s.Item.Notes[1].Delivery==null,"MCP reset note to item defaults");
            Check(s.Item.Notes[1].Tuning==null&&s.Item.Notes[1].Vibrato==0,"MCP clears tuning without touching lyrics");
            await Call("file",new{action="vocalMidi",name="VOCALOID.mid"});
            Check(MidiIO.Read(Path.Combine(folder,"VOCALOID.mid")).Tracks[0].Notes[1].Lyric=="く","MCP lyric MIDI handoff to VOCALOID7");
            await Call("file",new{action="vocalMidi",name="VOCALOID.mid"},true);
            await Call("command",new{id="vocaloid7"},true);
            await Call("file",new{action="import",name="Input.wav"});
            await Call("material",new{action="place",material=0,tick=0});
            await Call("audio",new{action="edit",clip=0,pan=68,gain=85});
            await Call("settings",new{rowHeight=80,grid=16,length=48,viewBrightness=60,videoWidth=960,videoRate=24});
            await Call("command",new{id="up",gesture="Ctrl+Shift+F"});
            await Call("library",new{id="i.3",tags="青",favorite=true});
            var sound=await Call("catalog",new{type="sounds",query="篠笛"});
            Check(sound["entries"].AsArray().Count==1,"Japanese catalog query");
            var newSounds=(await Call("catalog",new{type="sounds",query="グラニュラー"}))["entries"].AsArray();
            Check(newSounds.Count>=4&&newSounds.Any(x=>x["sound"].GetValue<int>()==233&&x["role"].ToString()=="パッド"&&x["description"].ToString().Length>12),"new granular synth metadata through MCP");
            await Call("window",new{action="enlarge",id="vocaloid"});
            var windows=await Call("state",new{section="windows"});
            Check(windows["items"].AsArray().Single(w=>w["id"].ToString()=="vocaloid")["enlarged"].GetValue<bool>()&&
                !windows["vocaloid"]["connected"].GetValue<bool>(),"MCP can enlarge the editor tab without starting a VST");
            await Call("window",new{action="enlarge",id="vocaloid",enabled=false});
            await Call("window",new{action="hide",id="vocaloid"});
            Check(s.Workspace.IsCurrent("arrange")&&!s.Workspace.Visible("vocaloid"),"MCP restores the layout and hides the editor");
            await Call("window",new{action="show",id="fxpanel"});
            await Call("window",new{action="dock",id="mix",target="arrange",zone="bottom"});
            await Call("file",new{action="save",name="Song.otoroom"});
            await Call("file",new{action="midi",name="Song.mid"});
            await Call("file",new{action="wav",name="Song.wav"});
            await Call("file",new{action="mp3",name="歌声.mp3",tracks=new[]{0},start=0,end=192,channels=1,rate=48000,bitRate=128,tailMs=0,normalize=true});
            var mp3=AudioAsset.Read(Path.Combine(folder,"歌声.mp3"));
            Check(mp3.OriginalRate==48000&&mp3.Channels==1&&mp3.Frames==s.Song.Frame(192)&&mp3.Peak(0,mp3.Frames)>.1,"MCP selected-track MP3 with trim and normalization");
            await Call("file",new{action="mp3",name="歌声.mp3"},true);
            await Call("file",new{action="mp3",name="無効.mp3",tracks=new[]{999}},true);
            Check(!File.Exists(Path.Combine(folder,"無効.mp3")),"MCP invalid selection writes no file");
            await Call("song",new{action="new"},true);
            await Call("file",new{action="open",name="Song.otoroom"},true);
            var copy=Song.Load(Path.Combine(folder,"Song.otoroom"));
            var track=copy.Tracks[0];
            Check(s.Work==work&&s.Modified&&copy.Bpm==136&&track.Items.Count==2&&track.Clips.Single().Pan==68&&copy.Bar==336&&track.Pan==-72,"real MCP saves a copy without switching projects");
            if(sdk!=null){
                var py=new ProcessStartInfo(Path.GetFullPath(sdk),"tests/McpSdk.py"){
                    CreateNoWindow=true,UseShellExecute=false,RedirectStandardInput=true,RedirectStandardOutput=true,
                    StandardInputEncoding=new UTF8Encoding(false),StandardOutputEncoding=new UTF8Encoding(false)
                };
                using var external=Process.Start(py);
                await external.StandardInput.WriteAsync(s.ConnectionConfig(true));
                external.StandardInput.Close();
                await external.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(40));
                Check(external.ExitCode==0,"external SDK client "+(await external.StandardOutput.ReadToEndAsync()).Trim());
            }
            s.SelectPart(0,0);s.Seek(0);
            await Studio16Checks.McpTools(s,folder,Call);
            s.Workspace.Activate("mcp");layout("Connected");
            using(var oneShot=Process.Start(setup)){
                await oneShot.StandardInput.WriteLineAsync("""{"jsonrpc":"2.0","id":50,"method":"ping"}""");
                oneShot.StandardInput.Close();
                var reply=await oneShot.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5));
                await oneShot.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
                Check(oneShot.ExitCode==0&&JsonNode.Parse(reply)["id"].GetValue<int>()==50,"MCP drains replies after stdin closes");
            }
            s.SetConnection(false,false);
            await client.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
            Check(client.HasExited,"stopping MCP disconnects process");
            s.SetConnection(true,true,work.Root);
            using var attached=Process.Start(setup);
            await attached.StandardInput.WriteLineAsync("""{"jsonrpc":"2.0","id":80,"method":"ping"}""");
            Check(JsonNode.Parse(await attached.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5)))["id"].GetValue<int>()==80,
                "project MCP key remains valid for the same project");
            var target=ProjectFolder.Create(ProjectFolder.Location(parent,"別名保存",true),s.Song);
            s.AdoptCopy(target);
            await attached.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
            Check(attached.HasExited&&s.Access==null,"Save As closes live stdio connection");
            s.SetConnection(true,true,target.Root);
            using var stale=Process.Start(setup);
            stale.StandardInput.Close();
            await stale.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(9));
            Check(stale.ExitCode!=0,"old stdio key cannot attach to another project");
        }finally{
            s.SetConnection(false,false);
            if(!client.HasExited)client.Kill();
        }
    }
}
