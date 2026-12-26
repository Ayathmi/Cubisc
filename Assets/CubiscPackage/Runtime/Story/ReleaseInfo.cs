using System;

namespace Cubisc.Story
{
    /// <summary>Optional game-library metadata and main menu, authored on a 1920 x 1080 canvas.</summary>
    [Serializable]
    public sealed class ReleaseInfo
    {
        // The workspace title stays independent. An empty release title follows the workspace.
        public string title = "", developer = "", publisher = "", description = "";
        public string coverAssetId = "", iconAssetId = "", backgroundAssetId = "", logoAssetId = "";
        public string buttonAssetId = "", buttonHoverAssetId = "", musicAssetId = "";
        public bool showTitle = true;
        public string titleColor = "FFFFFF", textColor = "FFFFFF", buttonColor = "282D33", hoverColor = "186962";

        // X and Y are centres measured from the upper left. Button Y is the first row.
        public int logoX = 960, logoY = 290, logoWidth = 690, logoHeight = 230;
        public int buttonX = 960, buttonY = 590, buttonWidth = 440, buttonHeight = 72, buttonGap = 16;
        public const int ButtonCount = 5;

        public string DisplayTitle(StoryProject project) => string.IsNullOrWhiteSpace(title) ? project.title : title;

        public bool ValidLayout()
        {
            return logoWidth >= 120 && logoWidth <= 1920 && logoHeight >= 64 && logoHeight <= 800 &&
                   logoX >= (logoWidth + 1) / 2 && logoX <= 1920 - (logoWidth + 1) / 2 &&
                   logoY >= (logoHeight + 1) / 2 && logoY <= 1080 - (logoHeight + 1) / 2 - TitleExtra() &&
                   buttonWidth >= 160 && buttonWidth <= 1600 && buttonHeight >= 42 && buttonHeight <= 144 &&
                   buttonGap >= 0 && buttonGap <= 96 &&
                   buttonX >= (buttonWidth + 1) / 2 && buttonX <= 1920 - (buttonWidth + 1) / 2 &&
                   buttonY >= (buttonHeight + 1) / 2 && buttonY <= MaxButtonY();
        }

        public int MaxButtonY() => 1080 - (buttonHeight + 1) / 2 - (ButtonCount - 1) * (buttonHeight + buttonGap);
        public int TitleExtra() => showTitle && !string.IsNullOrEmpty(logoAssetId) ? 104 : 0;
    }
}
