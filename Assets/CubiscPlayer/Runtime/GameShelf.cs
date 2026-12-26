using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Cubisc.Presentation;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace Cubisc.Player
{
    public sealed partial class PlayerApp
    {
        readonly List<Texture> covers = new List<Texture>();
        string query = "", selected;
        int tab, index;
        RectTransform shelf;
        InputField search;
        readonly string[] symbols = { "folders", "watch", "favorite" };
        string Filter(int id) => id switch { 1 => L("最近游玩","Recently played"), 2 => L("收藏","Favorites"), _ => L("全部游戏","All games") };

        void DrawLibrary()
        {
            Clear(content);
            Box(content,0,0,272,Height,Panel,false);
            Icon(content,"logo",28,34,52);
            Label(content,"Cubisc",94,27,158,38,29,White,true);
            Label(content,test?"PLAYER  /  TEST":"PLAYER",96,62,162,24,15,Mint,true);
            Label(content,L("游戏库","LIBRARY"),38,148,190,34,16,Muted,true);
            for (int id=0;id<3;id++)
            {
                int i=id;
                Btn(content,Filter(i),20,194+i*62,232,52,() => {tab=i;index=0;DrawLibrary();},
                    tab==i?Line:Panel,tab==i?Mint:White,symbols[i],true);
            }
            Btn(content,L("设置","Settings"),20,712,232,52,Settings,Panel,White,"tune",true);
            Box(content,28,780,216,1,Line,false);
            Label(content,"v"+Application.version,38,794,180,44,17,Muted);
            Btn(content,"",199,794,44,42,() => Confirm(L("退出 Player","Exit Player"),L("确定要退出吗？","Quit Cubisc Player?"),
                L("退出","Quit"),() => Application.Quit()),Panel,Muted,"close");

            Label(content,Filter(tab),316,36,400,60,36,White,true);
            var field = Box(content,900,43,370,50,Tile);
            field.GetComponent<Image>().raycastTarget = true;
            Icon(field,"find",16,14,22,Muted);
            search = field.gameObject.AddComponent<InputField>();
            search.targetGraphic = field.GetComponent<Image>();
            search.textComponent = Label(field,"",50,0,308,50,19);
            search.textComponent.resizeTextForBestFit = false;
            search.placeholder = Label(field,L("搜索游戏或开发者","Search titles or developers"),50,0,308,50,19,Muted);
            search.text = query;
            search.onValueChanged.AddListener(str => { query=str; index=0; ShowList(); });
            Btn(content,L("导入游戏","Import game"),1288,43,204,50,Browse,Mint,Dark,"add");
            shelf = Rect(content,"Games",316,125,1176,710);
            ShowList();
        }

        void ReleaseCovers()
        {
            foreach (var texture in covers) if (texture) Destroy(texture);
            covers.Clear();
        }
        async UniTask Cover(RectTransform host,LibraryGame game,bool icon)
        {
            try
            {
                string path = icon ? game.IconPath : game.CoverPath;
                if (string.IsNullOrEmpty(path)) return;
                var data = await UniTask.RunOnThreadPool(() => FileStoryAssets.ReadImageBytes(path));
                if (!host || !host.gameObject.activeInHierarchy) return;
                await UniTask.NextFrame();
                if (!host || !host.gameObject.activeInHierarchy) return;
                var src = FileStoryAssets.DecodeMedia(data);
                var size = host.sizeDelta;
                var photo = Rect(host,"Cover",0,0,size.x,size.y).gameObject.AddComponent<RawImage>();
                photo.raycastTarget = false;
                // Icons retain their full silhouette. The wider library banner uses centered cropping.
                size = StageFraming.Extent(photo,src,size,!icon);
                photo.rectTransform.sizeDelta = size;
                photo.rectTransform.anchoredPosition = Vector2.Scale(host.sizeDelta-size,new Vector2(.5f,-.5f));
                if (host.childCount > 1) host.GetChild(0).gameObject.SetActive(false);
                if (src.width > size.x*2 || src.height > size.y*2)
                {
                    var rt = new RenderTexture(Mathf.Max(1,(int)(size.x*2)),Mathf.Max(1,(int)(size.y*2)),0);
                    covers.Add(rt);
                    var uv = photo.uvRect;
                    var previous = RenderTexture.active;
                    try { Graphics.Blit(src,rt,uv.size,uv.position); }
                    finally { RenderTexture.active = previous; Destroy(src); }
                    photo.uvRect = new Rect(0,0,1,1);
                    photo.texture = rt;
                }
                else { covers.Add(src); photo.texture = src; }
                Fade(photo.rectTransform);
            }
            catch (Exception e) { Debug.LogWarning("Library image · "+e.Message); }
        }
        void ShowList()
        {
            Clear(shelf);
            ReleaseCovers();
            string needle = query.Trim();
            var list = library.Games.Where(g => (tab==0 || (tab==1 ? g.LastPlayedUtc.Ticks>0 : g.Favorite)) &&
                (g.Title.IndexOf(needle,StringComparison.OrdinalIgnoreCase)>=0 ||
                 g.Developer.IndexOf(needle,StringComparison.OrdinalIgnoreCase)>=0))
                .OrderByDescending(g=>g.LastPlayedUtc).ThenBy(g=>g.Title).ToList();
            if (list.Count==0)
            {
                var blank = Box(shelf,0,0,1176,692,Panel);
                bool empty = library.Games.Count==0;
                Icon(blank,empty?"folders":"find",542,172,92,Mint);
                Label(blank,empty?L("导入你的第一款游戏","Bring your first game to Cubisc"):L("没有匹配的游戏","No matching games"),
                    100,294,976,56,32,White,true,TextAnchor.MiddleCenter);
                Label(blank,empty?L("将 .cubisc 或 .zip 故事包拖到窗口中，或从电脑选择文件","Drop a .cubisc or .zip package here, or select a file on your computer")
                    : L("试试其他关键词或切换到全部游戏","Try a different search or switch to All games"),
                    60,360,1056,44,20,Muted,false,TextAnchor.MiddleCenter);
                Btn(blank,empty?L("选择故事包","Select package"):Filter(0),464,442,248,56,() =>
                    { if (empty) Browse(); else {tab=0;query="";DrawLibrary();} },Mint,Dark);
                return;
            }
            const int perPage=6;
            int pages=(list.Count+perPage-1)/perPage;
            index=Mathf.Clamp(index,0,pages-1);
            var visible=list.Skip(index*perPage).Take(perPage).ToList();
            var active=visible.FirstOrDefault(x=>x.ProjectId==selected)??visible[0];
            selected=active.ProjectId;
            for(int i=0;i<visible.Count;i++)
            {
                var g=visible[i];
                var r=Box(shelf,0,i*102,449,90,active==g?Line:Panel);
                Button(r,()=>{selected=g.ProjectId;ShowList();});
                if(g==active)Box(r,0,20,4,50,Mint);
                var avatar=Box(r,16,14,62,62,Bg);
                Icon(avatar,"play",17,17,28,active==g?Mint:Muted);
                Cover(avatar,g,true).Forget();
                Label(r,g.Title,98,11,304,39,22,White,true);
                Label(r,g.Developer==""?g.ContentVersion:g.Developer,98,50,303,26,16,Muted);
                if(g.Favorite)Icon(r,"favorite",409,32,22,Mint);
            }
            Label(shelf,list.Count+L(" 款游戏"," games"),0,631,196,40,17,Muted);
            Pager(shelf,275,631,index,pages,i=>{index=i;ShowList();});
            Detail(active);
        }

        void Detail(LibraryGame g)
        {
            var panel=Box(shelf,479,0,697,692,Panel);
            var art=Box(panel,16,16,665,300,Bg);
            Icon(art,"logo",281,98,104);
            Cover(art,g,false).Forget();
            Label(panel,g.Title,29,333,554,53,31,White,true);
            Btn(panel,"",618,334,49,46,()=>{library.SetFavorite(g.ProjectId,!g.Favorite);ShowList();},Tile,g.Favorite?Mint:Muted,g.Favorite?"favorite":"unfavorite").name="Favorite";
            var info = new[] { g.Developer, g.Publisher, g.ContentVersion }.Where(x=>!string.IsNullOrWhiteSpace(x)).Distinct();
            Label(panel,string.Join("   /   ",info),30,387,636,30,17,Mint);
            var description=Label(panel,g.Description,30,430,637,g.Description.Length>64?46:80,19,White,false,TextAnchor.UpperLeft,true);
            description.verticalOverflow=VerticalWrapMode.Truncate;
            if(g.Description.Length>64) Btn(panel,L("更多","More"),568,476,99,34,()=>Describe(g));
            string last=g.LastPlayedUtc.Ticks==0?L("尚未游玩","Not played yet"):g.LastPlayedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
            Label(panel,L("最近游玩  ","Last played   ")+last,30,522,404,36,17,Muted);
            Label(panel,L("总时长  ","Played   ")+$"{g.PlayedSeconds/3600:00}:{g.PlayedSeconds/60%60:00}:{g.PlayedSeconds%60:00}",
                418,522,246,36,17,Muted,false,TextAnchor.MiddleRight);
            Btn(panel,L("启动游戏","Play game"),30,571,290,56,()=>OpenGame(g.ProjectId),Mint,Dark,"play");
            Btn(panel,L("管理存档","Saves"),334,571,181,56,()=>Manage(g));
            Btn(panel,L("管理","Manage"),529,571,138,56,()=>ManageGame(g));
            Label(panel,L("将新版故事包拖进来即可更新","Drop a new package to update"),30,639,624,33,16,Muted);
        }
        void Describe(LibraryGame g)
        {
            var panel=Dialog(g.Title,860,580);
            var viewport=Box(panel,32,84,796,464,Tile,false,true);
            viewport.gameObject.AddComponent<RectMask2D>();
            var text=Label(viewport,g.Description,20,0,756,464,21,White,false,TextAnchor.UpperLeft,true);
            var list=Rect(viewport,"Description",0,0,796,Mathf.Max(464,text.preferredHeight+32));
            text.rectTransform.SetParent(list,false);
            text.rectTransform.anchoredPosition=new Vector2(20,-16);
            text.rectTransform.sizeDelta=new Vector2(756,list.sizeDelta.y-32);
            var scroll=viewport.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal=false;
            scroll.viewport=viewport;
            scroll.content=list;
            scroll.scrollSensitivity=48;
            scroll.movementType=ScrollRect.MovementType.Clamped;
        }

        void ManageGame(LibraryGame g)
        {
            var p=Dialog(g.Title,628,426);
            Label(p,L("当前修订  #","Revision  #")+g.RevisionId+"   ·   "+g.ContentVersion,32,75,560,34,18,Muted);
            Btn(p,L("从故事包更新","Update from package"),32,128,564,54,()=>{Close(); Browse();});
            Btn(p,L("校验已安装的内容","Verify installed files"),32,195,564,54,
                ()=>Work(L("校验游戏文件","Verifying game files"),(report,ct)=>{library.Verify(g.ProjectId,report,ct);return true;},
                    _=>Notice(L("校验通过","Files verified"))));
            Btn(p,g.CanRollback?L("切换到修订  #","Switch to revision  #")+g.PreviousRevisionId:L("没有其他修订","No other revision"),
                32,262,564,54,g.CanRollback?()=>Confirm(L("切换修订","Switch revision"),L("较新的存档可能无法在旧版中读取。存档会保留。",
                    "Newer saves may not load on an older revision. Saves will be kept."),L("切换","Switch"),
                    ()=>Work(L("校验并切换修订","Verifying revision"),(report,ct)=>library.Rollback(g.ProjectId,report,ct),_=>ShowList())):null);
            Btn(p,L("卸载游戏","Uninstall game"),32,329,564,54,()=>Confirm(L("卸载游戏","Uninstall game"),g.Title+"\n"+
                L("移除已安装的版本并保留存档。确定要卸载吗？","Remove installed versions and keep all saves?"),
                L("卸载","Uninstall"),()=>Work(L("卸载中","Removing files"),(_,__)=>{library.Uninstall(g.ProjectId);return true;},_=>ShowList()),null,true),
                Tile,Danger);
        }
    }
}
