using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
#if !UNITY_WEBGL || UNITY_EDITOR
using Mediapipe.Unity.Sample;
#endif

namespace Pinosaur.Exhibition
{
    public sealed class ExhibitResults : MonoBehaviour
    {
        [Serializable] public class Entry { public string name, portrait; public int score; }
        [Serializable] public class Table { public List<Entry> rows=new(); }
        const string BoardKey="Pinosaur.Exhibition.Leaderboard.v1";
        const int Capacity=5;
        ExhibitStation station;
        ExhibitView view;
        Table board;
        Material frame;
        Sprite dino;
        Texture2D shot;
        readonly List<Texture2D> thumbnails=new();
        TextMeshProUGUI nameLabel, status;
        string nickname="";
        float idle, countdown=-1;
        bool finished;
        public void Begin(ExhibitStation owner,ExhibitView ui,Shader shader,Sprite stamp)
        {
            station=owner;view=ui;frame=new Material(shader);dino=stamp;
            try {board=JsonUtility.FromJson<Table>(PlayerPrefs.GetString(BoardKey,"{}"));}
            catch(ArgumentException){board=null;}
            board ??= new Table();board.rows ??= new List<Entry>();
            DrawEntry();
        }
        void DrawEntry()
        {
            view.Clear();idle=40;
            view.Text("RUN COMPLETE",0,292,1160,64,47,ExhibitView.Mint);
            view.Text("SCORE   "+ExhibitStation.LastScore.ToString("000"),0,220,1120,58,37,Color.white);
            view.Text("YOUR NICKNAME", -245,153,665,39,19,ExhibitView.Muted);
            nameLabel=view.Text("",-245,94,665,64,40,Color.white);
            RefreshName();
            for(int i=0;i<26;i++)
            {
                char c=(char)('A'+i);
                view.Button(c.ToString(),-509+(i%9)*66,14-(i/9)*55,59,45,()=>Append(c));
            }
            view.Button("DELETE",-108,-151,120,40,Backspace);
            if(shot) view.Photo("Portrait",357,64,318,189,shot);
            else station.Stamp(357,80,110);
            view.Button(shot?"RETAKE PHOTO":"TAKE PHOTO",357,-61,240,49,StartPhoto);
            view.Button("SAVE SCORE",-156,-226,245,52,Save);
            view.Button("SKIP",156,-226,190,52,Skip);
            status=view.Text("Hold your fingertip over a key   /   Top 5 saved on this machine",0,-300,1150,49,23,ExhibitView.Muted);
        }
        void Append(char c){ if(finished || countdown>=0)return;idle=40;if(nickname.Length<10)nickname+=c;RefreshName(); }
        void Backspace(){ if(finished || countdown>=0)return;idle=40;if(nickname.Length>0)nickname=nickname.Substring(0,nickname.Length-1);RefreshName(); }
        void RefreshName(){nameLabel.text=nickname.Length==0?"_":nickname+"_";}
        void StartPhoto(){ if(!finished && countdown<0){countdown=3;idle=40;} }
        public void Tick()
        {
            idle-=Time.unscaledDeltaTime;
            if(finished)
            {
                status.text="Next player in "+Mathf.CeilToInt(Mathf.Max(0,idle));
                if(idle<=0)station.Go(ExhibitStation.Menu);return;
            }
            if(countdown>=0)
            {
                countdown-=Time.unscaledDeltaTime;
                if(countdown<=0)
                {
                    countdown=-1;var captured=Capture();
                    if(captured){if(shot)Destroy(shot);shot=captured;DrawEntry();status.text="Photo ready   /   Save score to keep it";}
                    else status.text="Camera unavailable   /   You can still save your score";
                }
                else status.text="Look at the camera   /   "+Mathf.CeilToInt(countdown);
                return;
            }
            foreach(char key in Input.inputString)
            {
                if(key=='\b')Backspace();
                else if(char.IsLetterOrDigit(key))Append(char.ToUpperInvariant(key));
            }
            if(idle<9) status.text="Returning to menu in "+Mathf.CeilToInt(Mathf.Max(0,idle));
            if(idle<=0)station.Go(ExhibitStation.Menu);
        }
        Texture2D Capture()
        {
#if !UNITY_WEBGL || UNITY_EDITOR
            var source=ImageSourceProvider.ImageSource;
            if(source==null || !source.isPrepared || !(source is Mediapipe.Unity.WebCamSource))return null;
            var tex=source.GetCurrentTexture(); if(!tex || tex.width<=16 || tex.height<=16)return null;
            return MakePortrait(tex,source.isFrontFacing,source.isVerticallyFlipped,(int)source.rotation);
#else
            return null;
#endif
        }
        Texture2D MakePortrait(Texture tex,bool mirror,bool flip,int rotation)
        {
            frame.SetTexture("_Stamp",dino.texture);
            frame.SetVector("_Flip",new Vector4(mirror?-1:1,flip?-1:1,0,0));
            frame.SetFloat("_Turn",rotation*Mathf.Deg2Rad);
            float aspect=tex.width/(float)tex.height;
            if(rotation%180!=0)aspect=1/aspect;
            frame.SetVector("_Crop",new Vector4(Mathf.Min(1,1.667f/aspect),Mathf.Min(1,aspect/1.667f),0,0));
            var previous=RenderTexture.active;
            var rt=RenderTexture.GetTemporary(320,192,0,RenderTextureFormat.ARGB32);
            try
            {
                Graphics.Blit(tex,rt,frame);RenderTexture.active=rt;
                var photo=new Texture2D(320,192,TextureFormat.RGB24,false);
                photo.ReadPixels(new Rect(0,0,320,192),0,0);photo.Apply();return photo;
            }
            finally{RenderTexture.active=previous;RenderTexture.ReleaseTemporary(rt);}
        }
        void Save()
        {
            if(finished || countdown>=0)return;
            var entry=new Entry{name=nickname.Length==0?"GUEST":nickname,score=ExhibitStation.LastScore,
                portrait=shot ? Convert.ToBase64String(shot.EncodeToJPG(75)) : ""};
            int index=board.rows.FindIndex(row=>row.score<entry.score);
            if(index<0)index=board.rows.Count;
            board.rows.Insert(index,entry);
            if(board.rows.Count>Capacity)board.rows.RemoveRange(Capacity,board.rows.Count-Capacity);
            PlayerPrefs.SetString(BoardKey,JsonUtility.ToJson(board));PlayerPrefs.Save();
            DrawBoard(index<Capacity ? "YOUR RANK   #"+(index+1) : "YOUR SCORE   "+entry.score);
        }
        void Skip(){if(!finished && countdown<0)DrawBoard("SCORE   "+ExhibitStation.LastScore);}
        void DrawBoard(string result)
        {
            finished=true;idle=8;view.Clear();
            view.Text("HIGH SCORES",0,286,1160,80,52,ExhibitView.Mint);
            view.Text(result,0,209,1000,52,26,Color.white);
            for(int i=0;i<board.rows.Count;i++)
            {
                var row=board.rows[i];float y=128-i*72;
                view.Box("Rank",0,y,930,62,ExhibitView.Panel);
                view.Text((i+1).ToString("00"),-381,y,80,60,31,ExhibitView.Mint);
                if(!string.IsNullOrEmpty(row.portrait))
                {
                    Texture2D thumb=new Texture2D(2,2);
                    try
                    {
                        if(thumb.LoadImage(Convert.FromBase64String(row.portrait))){thumbnails.Add(thumb);view.Photo("Portrait",-271,y,88,53,thumb);}
                        else Destroy(thumb);
                    }
                    catch(FormatException){Destroy(thumb);}
                }
                view.Text(row.name,-2,y,430,60,28,Color.white,TextAlignmentOptions.Left);
                view.Text(row.score.ToString("000"),327,y,175,56,30,Color.white);
            }
            if(board.rows.Count==0)view.Text("No scores saved yet",0,40,900,64,28,ExhibitView.Muted);
            status=view.Text("",0,-287,1000,45,24,ExhibitView.Muted);
        }
        void OnDestroy(){if(shot)Destroy(shot);if(frame)Destroy(frame);foreach(var t in thumbnails)if(t)Destroy(t);}
    }
}
