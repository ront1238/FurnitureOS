using NUnit.Framework;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using FurnitureOS.AR;

namespace FurnitureOS.Tests
{
    public class ARSupportMessagesTests
    {
        [Test]
        public void Ready_IsSupported_OnAllPlatforms()
        {
            Assert.That(ARSupportMessages.ForAvailability(ARSessionState.Ready, RuntimePlatform.Android),
                Is.EqualTo(ARSupportMessages.Supported));
            Assert.That(ARSupportMessages.ForAvailability(ARSessionState.Ready, RuntimePlatform.IPhonePlayer),
                Is.EqualTo(ARSupportMessages.Supported));
            Assert.That(ARSupportMessages.ForAvailability(ARSessionState.Ready, RuntimePlatform.WindowsEditor),
                Is.EqualTo(ARSupportMessages.Supported));
        }

        [Test]
        public void NeedsInstall_Android_MentionsArCore_NotArKit()
        {
            string message = ARSupportMessages.ForAvailability(ARSessionState.NeedsInstall, RuntimePlatform.Android);
            StringAssert.Contains("ARCore", message);
            StringAssert.Contains("Google Play", message);
            StringAssert.DoesNotContain("ARKit", message);
        }

        [Test]
        public void NeedsInstall_Ios_MentionsArKit_NotArCore()
        {
            string message = ARSupportMessages.ForAvailability(ARSessionState.NeedsInstall, RuntimePlatform.IPhonePlayer);
            StringAssert.Contains("ARKit", message);
            StringAssert.DoesNotContain("ARCore", message);
            StringAssert.DoesNotContain("Google Play", message);
        }

        [Test]
        public void Unsupported_Ios_MentionsArKitAndCameraPermission()
        {
            string message = ARSupportMessages.ForAvailability(ARSessionState.Unsupported, RuntimePlatform.IPhonePlayer);
            StringAssert.Contains("ARKit", message);
            StringAssert.Contains("камер", message);
            StringAssert.DoesNotContain("ARCore", message);
            StringAssert.DoesNotContain("Google Play", message);
        }

        [Test]
        public void Unsupported_AndroidAndEditor_HaveNoIosSpecificWording()
        {
            string android = ARSupportMessages.ForAvailability(ARSessionState.Unsupported, RuntimePlatform.Android);
            string editor = ARSupportMessages.ForAvailability(ARSessionState.Unsupported, RuntimePlatform.WindowsEditor);
            Assert.That(android, Is.EqualTo(ARSupportMessages.Unsupported));
            Assert.That(editor, Is.EqualTo(ARSupportMessages.Unsupported));
            StringAssert.DoesNotContain("ARKit", android);
            StringAssert.DoesNotContain("iPhone", editor);
        }

        [Test]
        public void RuntimeFailure_Ios_MentionsCameraPermission()
        {
            string ios = ARSupportMessages.ForRuntimeFailure(RuntimePlatform.IPhonePlayer);
            string android = ARSupportMessages.ForRuntimeFailure(RuntimePlatform.Android);
            StringAssert.Contains("камер", ios);
            StringAssert.DoesNotContain("ARCore", ios);
            Assert.That(android, Is.EqualTo(ARSupportMessages.RuntimeUnavailable));
        }

        [Test]
        public void CameraPermissionRequest_IsIosOnly_AndOnlyWhenNotGranted()
        {
            Assert.That(ARScanner.RequiresCameraPermissionRequest(RuntimePlatform.IPhonePlayer, false), Is.True);
            Assert.That(ARScanner.RequiresCameraPermissionRequest(RuntimePlatform.IPhonePlayer, true), Is.False);
            Assert.That(ARScanner.RequiresCameraPermissionRequest(RuntimePlatform.Android, false), Is.False);
            Assert.That(ARScanner.RequiresCameraPermissionRequest(RuntimePlatform.WindowsEditor, false), Is.False);
        }

        [Test]
        public void CameraDeniedIos_ExplainsHowToEnableCamera_AndOffersManualMode()
        {
            StringAssert.Contains("камер", ARSupportMessages.CameraDeniedIos);
            StringAssert.Contains("настройках iOS", ARSupportMessages.CameraDeniedIos);
            StringAssert.Contains("ручной режим", ARSupportMessages.CameraDeniedIos);
            StringAssert.DoesNotContain("ARCore", ARSupportMessages.CameraDeniedIos);
        }
    }
}
