using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Tables;

namespace Cubisc.Studio
{
    public sealed partial class StudioApp
    {
        const string LanguageKey="Cubisc.Studio.Locale";
        StringTable zhTable,enTable;
        SharedTableData tableKeys;
        static bool English { get; set; }
        static string L(string zh,string en)=>English?en:zh;
        // Only application strings go through this method. Authored dialogue, variable
        // names, asset paths and project names must remain byte-for-byte unchanged.
        static string T(string key)
        {
            if(string.IsNullOrEmpty(key)||!Instance)return key;
            var table=English?Instance.enTable:Instance.zhTable;
            return table?table.GetEntry(key)?.LocalizedValue??key:key;
        }
        string[][] errorTerms;
        string Diagnostic(string message)
        {
            if(!English||string.IsNullOrEmpty(message))return message;
            if(errorTerms==null)
                errorTerms=System.Array.ConvertAll(Resources.Load<TextAsset>("StudioDiagnostics").text.Split('\n'),line=>line.Trim().Split('|'));
            foreach(var term in errorTerms)
                if(term.Length==2&&message.Contains(term[0]))message=message.Replace(term[0],term[1]);
            return message;
        }
        void LoadStrings()
        {
            English=PlayerPrefs.GetString(LanguageKey,"zh-Hans")=="en";
            tableKeys=ScriptableObject.CreateInstance<SharedTableData>();
            tableKeys.TableCollectionName="Cubisc Studio";
            StringTable Make(string locale)
            {
                var t=ScriptableObject.CreateInstance<StringTable>();
                t.SharedData=tableKeys;t.LocaleIdentifier=new LocaleIdentifier(locale);return t;
            }
            zhTable=Make("zh-Hans");enTable=Make("en");
            foreach(string row in Resources.Load<TextAsset>("StudioLocales").text.Split('\n'))
            {
                int split=row.IndexOf('|');if(split<1||row[0]=='#')continue;
                var zh=row.Substring(0,split).Replace("\\n","\n");
                zhTable.AddEntry(zh,zh);
                enTable.AddEntry(zh,row.Substring(split+1).TrimEnd('\r').Replace("\\n","\n"));
            }
        }
        void ReleaseStrings()
        {
            if(zhTable)Destroy(zhTable);if(enTable)Destroy(enTable);if(tableKeys)Destroy(tableKeys);
        }
        void ToggleLanguage()
        {
            FlushEdits();English=!English;sound.UseEnglish=English;
            PlayerPrefs.SetString(LanguageKey,English?"en":"zh-Hans");PlayerPrefs.Save();
            Dismiss();Redraw();Appear(page);
        }
        void LanguageButton(Transform r,float x,float y)
            =>Btn(r,English?"中文":"EN",x,y,82,36,ToggleLanguage,"language",Tile,White,14);
    }
}
