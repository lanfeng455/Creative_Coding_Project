using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Pinosaur.Exhibition
{
    public sealed class ExhibitRound : MonoBehaviour
    {
        ExhibitStation station;
        ExhibitBasket basket;
        readonly List<ExhibitDrop> held=new();
        readonly List<char> supply=new();
        string[] words;
        string word;
        int serial, spawns;
        float remaining, deadline, interval, nextSpawn, nextSpill, stun, messageTime;
        TextMeshProUGUI target, clock, points, hint;
        Material trailMaterial;
        PalmBasketTracking palms;
        B2PalmBasket b2;
        Sprite bombSprite;
        string alternate;
        bool pourArmed;
        int tiltSide;
        double tiltStartedAt;
        TextMeshProUGUI gestureHint;
        const string PracticeDrops = "WXOOD!";
        const string Help="Catch every target letter in any order   /   Extras are OK   /   Avoid bombs";
        public void Begin(ExhibitStation owner, ExhibitView view,float seconds,float questionTime,string[] bank,PalmBasketTracking practice=null)
        {
            palms=practice; station=owner; remaining=seconds; interval=questionTime;
            words=Array.FindAll(bank ?? Array.Empty<string>(),ValidWord);
            if(words.Length==0) words=new[]{"WOOD","STONE"};
            trailMaterial=new Material(Shader.Find("Sprites/Default"));
            view.Box("Header",0,290,1280,140,ExhibitView.Panel);
            station.Stamp(-547,286,110);
            view.Text("DINO ASKS", -384,320,162,36,17,ExhibitView.Mint);
            target=view.Text("",-195,267,525,80,51,Color.white,TextAlignmentOptions.Left);
            points=view.Text("",193,295,250,66,32,Color.white);
            clock=view.Text("",474,305,218,66,32,ExhibitView.Mint);
            if(palms)
            {
                gestureHint=view.Text("",0,159,1220,70,28,ExhibitView.Mint);
                view.Text("R: recalibrate   /   M: mirror   /   F2: mouse test",0,-265,1200,40,18,ExhibitView.Muted);
            }
            else view.Button("END RUN",492,240,126,31,Finish);
            hint=view.Text(Help,0,-320,1220,48,21,ExhibitView.Muted);
            view.Box("Baseline",0,-286,1210,2,ExhibitView.Panel);
            basket=ExhibitBasket.Create(transform,this);
            NewWord(); UpdateBoard();
        }
        internal bool UsesPalmBasket => palms;
        internal void BeginB2(B2PalmBasket level, PalmBasketTracking tracking, ExhibitView view)
        {
            b2=level;
            palms=tracking;
            bombSprite=Resources.Load<Sprite>("BasketBomb");
            trailMaterial=new Material(Shader.Find("Sprites/Default"));
            target=view.Text("",0,0,1200,48,32,Color.white);
            gestureHint=view.Text("",0,0,1200,54,26,ExhibitView.Mint);
            hint=view.Text("",0,0,1240,40,18,ExhibitView.Muted);
            basket=ExhibitBasket.Create(transform,this);
        }

        internal void TickB2(Camera lens,bool mouse,ExhibitView view)
        {
            string primary=b2.PrimaryWord;
            if(word!=primary || alternate!=b2.AlternateWord)
            {
                ResetDrops();
                word=primary;
                alternate=b2.AlternateWord;
                messageTime=0;
                if(word!=null) UpdateTarget();
            }
            view.Root.gameObject.SetActive(word!=null);
            if(word==null)
            {
                var porch = b2.Homecoming;
                if (porch && porch.CurrentPhase == PorchHomecoming.Phase.BasketGift)
                {
                    bool hooked = porch.GiftOnHook;
                    bool tracked = palms.Read(lens, mouse, hooked);
                    bool handsReady = tracked && (palms.CanPour || (hooked && palms.HandsSeen == 2));
                    Vector2 position = handsReady ? b2.BasketPosition(palms, mouse) : (Vector2)basket.transform.position;
                    basket.Pose(true, position, palms.Angle, palms.Width, handsReady);
                    porch.MoveGiftBasket(position, basket.Width, handsReady);
                    return;
                }
                basket.Pose(false,palms.Position,0,palms.Width,false);
                return;
            }
            Rect field=b2.Playfield;
            float scale=Mathf.Min(field.width/1280f,field.height/340f);
            view.Root.position=field.center;
            view.Root.localScale=Vector3.one*scale;
            float halfHeight=field.height/(2*scale);
            target.rectTransform.anchoredPosition=Vector2.up*(halfHeight-24);
            gestureHint.rectTransform.anchoredPosition=Vector2.up*(halfHeight-72);
            hint.rectTransform.anchoredPosition=Vector2.down*(halfHeight-18);
            TickPalms(mouse,lens,Time.deltaTime);
        }
        static bool ValidWord(string w) => !string.IsNullOrEmpty(w) && w.Length<=8 &&
            Array.TrueForAll(w.ToCharArray(), c=>c>='A'&&c<='Z');
        void ResetDrops()
        {
            foreach(var item in held) if(item) Destroy(item.gameObject);
            held.Clear();
            foreach(var item in GetComponentsInChildren<ExhibitDrop>())
                if(item.Falling) Destroy(item.gameObject);
            serial++;
            supply.Clear(); spawns=0; nextSpawn=.25f;
            tiltSide=0; pourArmed=false;
        }
        void NewWord()
        {
            ResetDrops();
            // First prompt is always the accessible four-letter starter. Later prompts vary.
            if(serial==1) word=words[0];
            else
            {
                int start=Random.Range(0,words.Length);
                for(int i=0;i<words.Length;i++)
                {
                    string candidate=words[(start+i)%words.Length];
                    if(candidate!=word || i==words.Length-1){ word=candidate; break; }
                }
            }
            deadline=interval;
            AudioManager.Play(Sfx.DinoVoice);
            UpdateTarget();
        }
        static int Count(string s,char c)
        {
            int n=0; foreach(char letter in s) if(letter==c)n++; return n;
        }
        int HeldCount(char c)
        {
            int n=0; foreach(var item in held) if(item.Glyph==c)n++; return n;
        }
        string BestTarget()
        {
            if(alternate==null) return word;
            string letters=HeldString();
            return TypeWriterB1.MissingLetters(alternate,letters).Length <
                   TypeWriterB1.MissingLetters(word,letters).Length ? alternate : word;
        }
        bool Extra(ExhibitDrop item) => HeldCount(item.Glyph)>Count(BestTarget(),item.Glyph);
        bool IsSurplusAt(int index,string requested)
        {
            char glyph=held[index].Glyph;
            int allowed=Count(requested,glyph);
            for(int i=0;i<=index;i++) if(held[i].Glyph==glyph && --allowed<0) return true;
            return false;
        }
        void UpdateTarget()
        {
            var text=new StringBuilder();
            AppendTarget(text,word);
            if(alternate!=null) { text.Append("   /   "); AppendTarget(text,alternate); }
            target.text=text.ToString();
        }
        void AppendTarget(StringBuilder text,string requested)
        {
            for(int i=0;i<requested.Length;i++)
            {
                int occurrence=1;for(int j=0;j<i;j++) if(requested[j]==requested[i]) occurrence++;
                text.Append(occurrence<=HeldCount(requested[i]) ? "<color=#FFFFFF>" : "<color=#95A2A6>");
                text.Append(requested[i]).Append("</color> ");
            }
        }
        public void Tick(ExhibitInput input,Camera lens)
        {
            float dt=Time.deltaTime;
            if(palms)
            {
                TickPalms(input.IsSimulated,lens,dt);
                return;
            }
            remaining-=dt; deadline-=dt; nextSpawn-=dt; nextSpill-=dt; stun-=dt;
            if(remaining<=0){ Finish(); return; }
            if(deadline<=0){NewWord();Message("New word");}
            if(nextSpawn<=0){Spawn(); nextSpawn=.66f;}
            bool valid=input.Basket(lens,out var at,out var angle,out var width,out _);
            at.x=Mathf.Clamp(at.x,-6.16f+width*.5f,6.16f-width*.5f);
            at.y=Mathf.Clamp(at.y,-2.17f,1.45f);
            bool live=valid && stun<=0;
            if (valid) basket.Pose(stun<=0,at,Mathf.Clamp(angle,-70,70),width,live);
            else basket.Pose(stun<=0,basket.transform.position,basket.transform.eulerAngles.z,
                Mathf.Max(1.5f,basket.Width),false);
            if(live && Mathf.Abs(angle)>=35 && nextSpill<=0) Spill(angle>0?-1:1);
            if(messageTime>0){messageTime-=dt;if(messageTime<=0)hint.text=Help;}
            else if(!valid)hint.text="Show both hands to bring back the basket";
            else hint.text=Help;
            LayoutHeld(); UpdateBoard();
        }
        void TickPalms(bool mouse,Camera lens,float dt)
        {
            bool valid=palms.Read(lens,mouse);
            Vector2 position=b2 ? b2.BasketPosition(palms,mouse) : palms.Position;
            if(!valid)
            {
                tiltSide=0;pourArmed=false;
                basket.Pose(true,position,palms.Angle,palms.Width,false);
                gestureHint.text=palms.Progress>0 && !palms.Calibrated
                    ? "Hold steady   /   "+Mathf.Max(1,Mathf.CeilToInt((1-palms.Progress)*3))
                    : palms.Hint;
                hint.text=palms.Calibrated ? "Your letters are safe" : "Cup both hands like a bowl   /   F2: mouse test";
                return;
            }
            stun-=dt;nextSpawn-=dt;messageTime-=dt;
            if(nextSpawn<=0){Spawn();nextSpawn=b2 ? .56f : 1.24f;}
            basket.Pose(stun<=0,position,palms.Angle,palms.Width,stun<=0);
            float tilt=palms.Angle;
            if(!palms.CanPour || stun>0)pourArmed=false;
            else if(Mathf.Abs(tilt)<16)pourArmed=true;
            int side=!pourArmed || Mathf.Abs(tilt)<30 ? 0 : (tilt>0 ? -1 : 1);
            if(side!=tiltSide)tiltStartedAt=palms.PoseTime;
            tiltSide=side;
            if(side!=0 && palms.PoseTime-tiltStartedAt>=.25)
            {
                Spill(side);pourArmed=false;
            }
            gestureHint.text=stun>0 ? "BURST" : side!=0 ? "Level your hands to catch" : "";
            if(messageTime<=0)hint.text=mouse
                ? "Mouse: move basket   /   Q or E: tilt   /   F2: camera"
                : "Catch every target letter in any order   /   Extras are OK";
            LayoutHeld();
            if(!b2) UpdateBoard();
        }
        void UpdateBoard()
        {
            clock.text=palms ? "PRACTICE" : "TIME  "+Mathf.CeilToInt(Mathf.Max(0,remaining)).ToString("00");
            points.text="SCORE  "+ExhibitStation.LastScore.ToString("000");
        }
        void Spawn()
        {
            char glyph;
            if(palms && !b2) glyph=PracticeDrops[spawns%PracticeDrops.Length];
            else if(b2 ? spawns%14==13 : spawns>0 && spawns%9==0) glyph='!';
            else if(b2 ? spawns%14==7 : spawns>0 && spawns%5==0) glyph=B1Text.RandomLetter();
            else
            {
                if(supply.Count==0)
                {
                    string missing=TypeWriterB1.MissingLetters(word,HeldString());
                    supply.AddRange(missing.Length==0 ? word : missing);
                    if(alternate!=null) supply.AddRange(TypeWriterB1.MissingLetters(alternate,HeldString()));
                }
                int i=Random.Range(0,supply.Count);glyph=supply[i];supply.RemoveAt(i);
            }
            spawns++;
            var drop=new GameObject(glyph=='!' ? "Bomb" : "Letter "+glyph).AddComponent<ExhibitDrop>();
            drop.transform.SetParent(transform);
            float x=Random.Range(-4.85f,4.85f);
            if(palms) x=Mathf.Sin((spawns-1)*1.6f)*2.5f;
            drop.transform.position=b2 ? b2.DropPosition(glyph=='!') : new Vector2(x,2.03f);
            drop.Initialize(glyph,serial,trailMaterial,Random.Range(1.38f,1.68f),
                b2 ? Color.white : ExhibitView.Muted,bombSprite);
        }
        string HeldString()
        {
            var s=new StringBuilder(held.Count);foreach(var item in held)s.Append(item.Glyph);return s.ToString();
        }
        internal void Catch(ExhibitDrop item)
        {
            if(!item.Falling || item.Question!=serial || stun>0 || (!b2 && remaining<=0))return;
            if(b2 && (word==null || word!=b2.PrimaryWord || alternate!=b2.AlternateWord)) return;
            item.Hold(basket.transform);
            if(item.Glyph=='!')
            {
                B1Burst.Shatter(basket.transform.position,ExhibitView.Alert,20,2.6f);
                foreach(var h in held)h.Eject(new Vector2(Random.Range(-3f,3f),Random.Range(2f,4f)));
                held.Clear();supply.Clear();Destroy(item.gameObject);stun=.52f;
                basket.Pose(false,basket.transform.position,0,basket.Width,false);
                AudioManager.Play(Sfx.ThreatHit);Message("BURST   /   Basket cleared");UpdateTarget();return;
            }
            held.Add(item);LayoutHeld();UpdateTarget();AudioManager.Play(Sfx.LetterRecord);
            if(Extra(item))Message("Extra "+item.Glyph+"   /   Keep catching");
            if(b2 && HeldCount(item.Glyph)>=Mathf.Max(Count(word,item.Glyph),alternate==null ? 0 : Count(alternate,item.Glyph)))
                supply.RemoveAll(letter=>letter==item.Glyph);
            CheckComplete();
        }
        void Spill(int direction)
        {
            int i=held.FindLastIndex(Extra);
            if(i<0)return;
            var extra=held[i];held.RemoveAt(i);extra.Eject(new Vector2(direction*2.6f,-.3f));
            nextSpill=.32f;AudioManager.Play(Sfx.LetterDelete);UpdateTarget();CheckComplete();
        }
        void LayoutHeld()
        {
            // Only two rows fit in the basket. All collected letters still count toward the word.
            const int visibleLimit=10;
            if(held.Count>visibleLimit)held[held.Count-visibleLimit-1].gameObject.SetActive(false);
            int first=Mathf.Max(0,held.Count-visibleLimit);
            string requested=BestTarget();
            for(int i=first;i<held.Count;i++)
            {
                if(!held[i].gameObject.activeSelf)held[i].gameObject.SetActive(true);
                int row=(i-first)/5, start=first+row*5, count=Mathf.Min(5,held.Count-start);
                float dx=(i-start-(count-1)*.5f)*Mathf.Min(.3f,basket.Width*.6f/Mathf.Max(count-1,1));
                float height=-.32f+row*.22f;
                if(palms && IsSurplusAt(i,requested))
                {
                    height+=.19f;
                    dx+=-Mathf.Clamp(palms.Angle/30f,-1f,1f)*basket.Width*.13f;
                }
                held[i].transform.localPosition=new Vector3(dx,height,0);
            }
        }
        void CheckComplete()
        {
            string answer=BestTarget();
            if(TypeWriterB1.MissingLetters(answer,HeldString()).Length!=0)return;
            if(b2)
            {
                if(b2.Deliver(answer))
                {
                    B1Burst.Shatter(basket.transform.position,ExhibitView.Mint,14,2.4f);
                    ResetDrops();
                    UpdateTarget();
                }
                return;
            }
            ExhibitStation.LastScore+=word.Length*10;
            B1Burst.Shatter(basket.transform.position,ExhibitView.Mint,14,2.4f);
            AudioManager.Play(Sfx.DinoHappy);Message(word+"   +"+(word.Length*10));NewWord();UpdateBoard();
        }
        void Message(string s){hint.text=s;messageTime=1.65f;}
        void Finish(){station.Go(ExhibitStation.Scores);}
        void OnDestroy(){if(trailMaterial)Destroy(trailMaterial);}
    }
}
