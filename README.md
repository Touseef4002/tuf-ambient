# TUF Ambient

TUF Ambient gradually fades a compatible ASUS TUF keyboard toward the average color of your primary display. The Windows app samples a 32 × 18 image about 15 times per second, processes it locally, and sends temporary RGB updates through the ASUS System Control Interface driver.

## Build

On 64-bit Windows with the .NET Framework 4.x compiler installed, open PowerShell in the repository folder and run

```powershell
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /optimize+ /out:TufAmbient.exe TufAmbient.cs
```

## Use

1. Note your current lighting settings. Select **Static** in Armoury Crate and turn off Aura Sync for the keyboard. If Windows Dynamic Lighting controls it, turn that off for the trial.
2. Open `TufAmbient.exe` and click **Try for 1 minute** or **Start sync**. A compatible keyboard must expose a supported RGB endpoint through the ASUS driver.
3. Click **Stop** or close the window to end capture. Reapply your usual lighting effect and restore your earlier lighting settings. To uninstall, delete the executable.

You can change **Transition speed** while syncing. For a sustained scene change, **Slow** covers about 90% of the fade in 2.4 seconds, **Normal** (the default) in 1.2 seconds, and **Fast** in 0.4 seconds. The keyboard updates when any smoothed RGB channel moves at least three levels (out of 255) from the last color sent. This suppresses small fluctuations while letting gradual shifts accumulate.

## Test

The built-in check covers color averaging, all three transition speeds at different sampling intervals, suppression of small fluctuations, gradual color shifts, and driver packet formatting. It runs without accessing the screen or keyboard. A successful check returns zero.

```powershell
(Start-Process .\TufAmbient.exe -ArgumentList '--self-test' -Wait -PassThru).ExitCode
```

## Acknowledgments

The keyboard driver protocol used here was informed by [shantoshdurai's SyncRGB Ambient Light project](https://github.com/shantoshdurai/SyncRGB-Ambient-Light/tree/0009bfd575d57918cc79792884023e90afc1bb2e/asus-keyboard-sync).

TUF Ambient is available under the [MIT License](LICENSE).
