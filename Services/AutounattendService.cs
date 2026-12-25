using System.Security;
using System.Text;

namespace Calcium.Services;

public class AutounattendOptions
{
    public bool BypassHardwareChecks { get; set; } = true;
    public bool BypassMicrosoftAccount { get; set; } = true;
    public bool CreateLocalAccount { get; set; } = true;
    public string LocalUsername { get; set; } = "Admin";
    public string LocalPassword { get; set; } = "";
    public bool AutoLogon { get; set; }
    public bool SkipOobeScreens { get; set; } = true;
    public bool DisableTelemetry { get; set; } = true;
    public bool DisableAiFeatures { get; set; } = true;
    public bool DisableBingAndAds { get; set; } = true;
    public bool ShowFileExtensions { get; set; } = true;
    public bool ClassicContextMenu { get; set; } = true;
    public bool HideTaskbarWidgets { get; set; } = true;
    public bool DisableMouseAccel { get; set; }
}

/// <summary>
/// Generates a clean, valid Windows 11 autounattend.xml ready to drop onto the root of a bootable USB installer.
/// </summary>
public static class AutounattendService
{
    public static string Generate(AutounattendOptions o)
    {
        var sb = new StringBuilder();
        sb.AppendLine(@"<?xml version=""1.0"" encoding=""utf-8""?>");
        sb.AppendLine(@"<unattend xmlns=""urn:schemas-microsoft-com:unattend"" xmlns:wcm=""http://schemas.microsoft.com/WMIConfig/2002/State"">");

        // 1. windowsPE — hardware requirement bypasses
        if (o.BypassHardwareChecks)
        {
            sb.AppendLine(@"  <settings pass=""windowsPE"">");
            sb.AppendLine(@"    <component name=""Microsoft-Windows-Setup"" processorArchitecture=""amd64"" publicKeyToken=""31bf3856ad364e35"" language=""neutral"" versionScope=""nonSxS"">");
            sb.AppendLine(@"      <RunSynchronous>");
            AddSyncCmd(sb, 1, @"reg.exe add ""HKLM\SYSTEM\Setup\LabConfig"" /v BypassTPMCheck /t REG_DWORD /d 1 /f");
            AddSyncCmd(sb, 2, @"reg.exe add ""HKLM\SYSTEM\Setup\LabConfig"" /v BypassSecureBootCheck /t REG_DWORD /d 1 /f");
            AddSyncCmd(sb, 3, @"reg.exe add ""HKLM\SYSTEM\Setup\LabConfig"" /v BypassRAMCheck /t REG_DWORD /d 1 /f");
            AddSyncCmd(sb, 4, @"reg.exe add ""HKLM\SYSTEM\Setup\LabConfig"" /v BypassStorageCheck /t REG_DWORD /d 1 /f");
            AddSyncCmd(sb, 5, @"reg.exe add ""HKLM\SYSTEM\Setup\LabConfig"" /v BypassCPUCheck /t REG_DWORD /d 1 /f");
            sb.AppendLine(@"      </RunSynchronous>");
            sb.AppendLine(@"    </component>");
            sb.AppendLine(@"  </settings>");
        }

        // 2. specialize — BypassNRO & machine-level privacy policies
        var specCmds = new List<string>();
        if (o.BypassMicrosoftAccount)
            specCmds.Add(@"reg.exe add ""HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\OOBE"" /v BypassNRO /t REG_DWORD /d 1 /f");
        if (o.DisableTelemetry)
            specCmds.Add(@"reg.exe add ""HKLM\SOFTWARE\Policies\Microsoft\Windows\DataCollection"" /v AllowTelemetry /t REG_DWORD /d 0 /f");
        if (o.DisableBingAndAds)
            specCmds.Add(@"reg.exe add ""HKLM\SOFTWARE\Policies\Microsoft\Windows\CloudContent"" /v DisableWindowsConsumerFeatures /t REG_DWORD /d 1 /f");
        if (o.DisableAiFeatures)
            specCmds.Add(@"reg.exe add ""HKLM\SOFTWARE\Policies\Microsoft\Windows\WindowsAI"" /v DisableAIDataAnalysis /t REG_DWORD /d 1 /f");

        if (specCmds.Count > 0)
        {
            sb.AppendLine(@"  <settings pass=""specialize"">");
            sb.AppendLine(@"    <component name=""Microsoft-Windows-Deployment"" processorArchitecture=""amd64"" publicKeyToken=""31bf3856ad364e35"" language=""neutral"" versionScope=""nonSxS"">");
            sb.AppendLine(@"      <RunSynchronous>");
            for (int i = 0; i < specCmds.Count; i++)
                AddSyncCmd(sb, i + 1, specCmds[i]);
            sb.AppendLine(@"      </RunSynchronous>");
            sb.AppendLine(@"    </component>");
            sb.AppendLine(@"  </settings>");
        }

        // 3. oobeSystem — local account, OOBE skip, and first-logon tweaks
        var firstLogonCmds = BuildFirstLogonCommands(o);
        if (o.CreateLocalAccount || o.SkipOobeScreens || firstLogonCmds.Count > 0)
        {
            sb.AppendLine(@"  <settings pass=""oobeSystem"">");
            sb.AppendLine(@"    <component name=""Microsoft-Windows-Shell-Setup"" processorArchitecture=""amd64"" publicKeyToken=""31bf3856ad364e35"" language=""neutral"" versionScope=""nonSxS"">");

            var safeUser = EscapeXml(string.IsNullOrWhiteSpace(o.LocalUsername) ? "Admin" : o.LocalUsername.Trim());
            var safePass = EscapeXml(o.LocalPassword ?? "");

            if (o.CreateLocalAccount)
            {
                sb.AppendLine(@"      <UserAccounts>");
                sb.AppendLine(@"        <LocalAccounts>");
                sb.AppendLine(@"          <LocalAccount wcm:action=""add"">");
                sb.AppendLine($@"            <Name>{safeUser}</Name>");
                sb.AppendLine($@"            <DisplayName>{safeUser}</DisplayName>");
                sb.AppendLine(@"            <Group>Administrators</Group>");
                sb.AppendLine(@"            <Password>");
                sb.AppendLine($@"              <Value>{safePass}</Value>");
                sb.AppendLine(@"              <PlainText>true</PlainText>");
                sb.AppendLine(@"            </Password>");
                sb.AppendLine(@"          </LocalAccount>");
                sb.AppendLine(@"        </LocalAccounts>");
                sb.AppendLine(@"      </UserAccounts>");

                if (o.AutoLogon)
                {
                    sb.AppendLine(@"      <AutoLogon>");
                    sb.AppendLine(@"        <Enabled>true</Enabled>");
                    sb.AppendLine(@"        <LogonCount>1</LogonCount>");
                    sb.AppendLine($@"        <Username>{safeUser}</Username>");
                    sb.AppendLine(@"        <Password>");
                    sb.AppendLine($@"          <Value>{safePass}</Value>");
                    sb.AppendLine(@"          <PlainText>true</PlainText>");
                    sb.AppendLine(@"        </Password>");
                    sb.AppendLine(@"      </AutoLogon>");
                }
            }

            if (o.SkipOobeScreens)
            {
                sb.AppendLine(@"      <OOBE>");
                sb.AppendLine(@"        <HideEULAPage>true</HideEULAPage>");
                sb.AppendLine(@"        <HideLocalAccountScreen>true</HideLocalAccountScreen>");
                sb.AppendLine(@"        <HideOEMRegistrationScreen>true</HideOEMRegistrationScreen>");
                sb.AppendLine(@"        <HideOnlineAccountScreens>true</HideOnlineAccountScreens>");
                sb.AppendLine(@"        <HideWirelessSetupInOOBE>true</HideWirelessSetupInOOBE>");
                sb.AppendLine(@"        <ProtectYourPC>3</ProtectYourPC>");
                sb.AppendLine(@"      </OOBE>");
            }

            if (firstLogonCmds.Count > 0)
            {
                sb.AppendLine(@"      <FirstLogonCommands>");
                for (int i = 0; i < firstLogonCmds.Count; i++)
                {
                    sb.AppendLine(@"        <SynchronousCommand wcm:action=""add"">");
                    sb.AppendLine($@"          <Order>{i + 1}</Order>");
                    sb.AppendLine($@"          <CommandLine>{EscapeXml(firstLogonCmds[i])}</CommandLine>");
                    sb.AppendLine(@"        </SynchronousCommand>");
                }
                sb.AppendLine(@"      </FirstLogonCommands>");
            }

            sb.AppendLine(@"    </component>");
            sb.AppendLine(@"  </settings>");
        }

        sb.AppendLine(@"</unattend>");
        return sb.ToString();
    }

    private static List<string> BuildFirstLogonCommands(AutounattendOptions o)
    {
        var cmds = new List<string>();
        if (o.DisableAiFeatures)
            cmds.Add(@"reg.exe add ""HKCU\Software\Policies\Microsoft\Windows\WindowsCopilot"" /v TurnOffWindowsCopilot /t REG_DWORD /d 1 /f");
        if (o.DisableBingAndAds)
        {
            cmds.Add(@"reg.exe add ""HKCU\Software\Policies\Microsoft\Windows\Explorer"" /v DisableSearchBoxSuggestions /t REG_DWORD /d 1 /f");
            cmds.Add(@"reg.exe add ""HKCU\Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo"" /v Enabled /t REG_DWORD /d 0 /f");
        }
        if (o.ShowFileExtensions)
            cmds.Add(@"reg.exe add ""HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced"" /v HideFileExt /t REG_DWORD /d 0 /f");
        if (o.HideTaskbarWidgets)
            cmds.Add(@"reg.exe add ""HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced"" /v TaskbarDa /t REG_DWORD /d 0 /f");
        if (o.ClassicContextMenu)
            cmds.Add(@"reg.exe add ""HKCU\Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32"" /ve /d """" /f");
        if (o.DisableMouseAccel)
        {
            cmds.Add(@"reg.exe add ""HKCU\Control Panel\Mouse"" /v MouseSpeed /t REG_SZ /d ""0"" /f");
            cmds.Add(@"reg.exe add ""HKCU\Control Panel\Mouse"" /v MouseThreshold1 /t REG_SZ /d ""0"" /f");
            cmds.Add(@"reg.exe add ""HKCU\Control Panel\Mouse"" /v MouseThreshold2 /t REG_SZ /d ""0"" /f");
        }
        return cmds;
    }

    private static void AddSyncCmd(StringBuilder sb, int order, string path)
    {
        sb.AppendLine(@"        <RunSynchronousCommand wcm:action=""add"">");
        sb.AppendLine($@"          <Order>{order}</Order>");
        sb.AppendLine($@"          <Path>{EscapeXml(path)}</Path>");
        sb.AppendLine(@"        </RunSynchronousCommand>");
    }

    private static string EscapeXml(string s) => SecurityElement.Escape(s) ?? "";
}
