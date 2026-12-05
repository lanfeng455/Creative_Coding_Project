using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace Pinosaur.Exhibition.Editor
{
    public static class ExhibitionBuild
    {
        [MenuItem("Pinosaur/Exhibition/Build macOS player")]
        public static void BuildMac()
        {
            string directory=EditorUtility.SaveFolderPanel("Build Pinosaur exhibition", "", "");
            if(!string.IsNullOrEmpty(directory)) Build(Path.Combine(directory,"Pinosaur.app"));
        }
        public static void Build(string output)
        {
            string previous=PlayerSettings.iOS.microphoneUsageDescription;
            string previousTitle=PlayerSettings.productName;
            string previousCompany=PlayerSettings.companyName;
            try
            {
                PlayerSettings.productName="Pinosaur";
                PlayerSettings.companyName="Pinosaur Exhibition";
                // Unity checks every included assembly, even though the exhibit only opens the camera.
                if(string.IsNullOrWhiteSpace(previous))
                    PlayerSettings.iOS.microphoneUsageDescription="Other Pinosaur modes use the microphone for voice input.";
                string[] scenes={"Assets/Exhibition/Scenes/ExhibitMenu.unity",
                    "Assets/Exhibition/Scenes/ExhibitGame.unity","Assets/Exhibition/Scenes/ExhibitScores.unity"};
                BuildReport report=BuildPipeline.BuildPlayer(scenes,output,BuildTarget.StandaloneOSX,BuildOptions.None);
                if(report.summary.result!=BuildResult.Succeeded)throw new BuildFailedException("Exhibition build: "+report.summary.result);
            }
            finally
            {
                PlayerSettings.iOS.microphoneUsageDescription=previous;
                PlayerSettings.productName=previousTitle;
                PlayerSettings.companyName=previousCompany;
            }
        }
    }
}
