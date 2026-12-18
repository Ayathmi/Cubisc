using System;
using UnityEngine;
using UnityEngine.UI;

namespace Cubisc.Studio
{
    public sealed partial class StudioApp
    {
        RectTransform leavePrompt;
        bool quitApproved, resumePreview, resumeTimeline;

        // Veto the first native close while the author decides. A second close cannot
        // bypass the open prompt. Only the explicit Yes/No path reissues Quit.
        bool WantsToQuit()
        {
            if (quitApproved || P == null) return true;
            if (leavePrompt) return false;
            try
            {
                FlushEdits();
                if (!dirty) return true;
                AskBeforeLeaving(true);
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                Notify(error.Message, true);
            }
            return false;
        }

        void AskBeforeLeaving(bool quit)
        {
            if (leavePrompt) return;
            ClearHints();
            resumePreview = preview != null && !frozen;
            resumeTimeline = cut != null && cut.playing;
            if (resumePreview) PausePreview(true);
            if (resumeTimeline) PauseDesk();

            // Preserve any open desk, preview or settings panel behind the decision.
            leavePrompt = Box(canvas.transform, 0, 0, W, H, "000000AD", null, true);
            leavePrompt.name = "SaveBeforeLeaving";
            leavePrompt.anchorMin = Vector2.zero;
            leavePrompt.anchorMax = Vector2.one;
            leavePrompt.offsetMin = leavePrompt.offsetMax = Vector2.zero;
            toast.SetAsLastSibling();
            var dialog = Box(leavePrompt,0,0,540,222,Panel,"rounded",true);
            dialog.anchorMin = dialog.anchorMax = dialog.pivot = Vector2.one * .5f;
            dialog.anchoredPosition = Vector2.zero;
            Appear(dialog);
            Label(dialog, quit ? L("退出 Cubisc Studio","Quit Cubisc Studio") : L("返回项目主页","Return home"),
                25,18,442,32,20,White,true);
            Btn(dialog,"",482,16,34,34,CancelLeave,"close");
            Label(dialog,P.title,25,61,486,30,16,White,true);
            Label(dialog,L("项目有未保存的更改，是否保存？","Save changes to this project before leaving?"),
                25,95,486,36,16,Muted);
            Btn(dialog,L("是","Yes"),181,157,102,41,()=>CompleteLeave(quit,true),null,Accent).name="Leave.Yes";
            Btn(dialog,L("否","No"),295,157,102,41,()=>CompleteLeave(quit,false)).name="Leave.No";
            Btn(dialog,L("取消","Cancel"),409,157,106,41,CancelLeave).name="Leave.Cancel";
        }

        void RemoveLeavePrompt()
        {
            leavePrompt.gameObject.SetActive(false);
            Destroy(leavePrompt.gameObject);
            leavePrompt = null;
        }

        void CancelLeave()
        {
            if (!leavePrompt) return;
            RemoveLeavePrompt();
            if (resumePreview && preview != null) PausePreview(false);
            if (resumeTimeline && cut != null && !cut.playing) ToggleDesk();
        }

        void CompleteLeave(bool quit, bool save)
        {
            if (!leavePrompt) return;
            // A failed write is reported by the button guard and keeps all three choices available.
            if (save) Save();
            RemoveLeavePrompt();
            if (!quit) { CloseProject(); return; }
            quitApproved = true;
            Application.Quit();
        }
    }
}
