# Enhanced Output Modes for OpenTabletDriver

## Features

- Add support for Native Touch APIs (for supported OSes & tablets),
( Fallback to single touch mouse mode for unsupported OSes )
- Allow plugins to directly access tablet and aux reports. (0.5.x only)
- Has support for the base OpenTabletDriver output modes as well as VoiD's (Windows Ink & Vmulti),
- Post Elements feed initialization for pipeline elements via `IInitialize`.

## Supported Versions

- OpenTabletDriver v0.5.3.3
- OpenTabletDriver v0.6.7.0

## Supported OSes

- Windows 10 & 11 ( Absolute Mode as Touch Screen only )
- Linux

## Touch Supported Tablets (Tested)

- Wacom PTH-x51,
- Wacom CTH-xxx,

## Installation

1. Download the latest release from the [releases page](https://github.com/Mrcubix/OTD.EnhancedOutputMode/releases/latest)
2. Open the plugin manager in OpenTabletDriver
3. Drag the downloaded .zip file into the plugin manager

## How to Enable Touch

Touch is disabled by default, to prevent any conflict of inputs between the pen and your hand.
To enable touch, you can follow these steps:

- Open OpenTabletDriver's UX,
- Go to the `Filters` tab,
- Click on Touch Settings, tick `Enable Touch Settings` & `Toggle Touch`,
- (Optional) To use the native Touch API, tick `Native Touch Support (Experimental)`.

![Touch Settings](/images/Touch-Settings.png)

Just doing this might not be enough if the touch resolution of your tablet is different from the Wacom CTH tablets,
In which case you will need to set these values manually using the following steps:

- You might want to open the debugger (Tablet -> Tablet Debugger in the top menu bar),
- Move your finger slowly to the bottom right of the tablet until the touch values stop changing, 
- Take note of the X and Y values,
- Write these values in `MaxX` & `MaxY` in the `Touch Settings` plugin.
- Save & Apply and it should work as expected.

## What about Touch Gestures ?

If native Touch Support isn't available for your platform, or doesn't suit your use-case, give the following a try :

- For Non-Native Touch Gestures, see the [Touch Gestures Plugin](https://github.com/Mrcubix/Touch-Gestures) (Available via the Plugin Manager)

## How to make a plugin based on OTD.EnhancedOutputMode.Lib ?

Clone the repo into a git submodule with:

```bash
git submodule add .modules/OTD.EnhancedOutputMode
```

Add a reference to the plugin in your project file:

```xml
<ItemGroup>
    <ProjectReference Include=".modules/OTD.EnhancedOutputMode/OTD.EnhancedOutputMode.Lib/OTD.EnhancedOutputMode.Lib.csproj" />
</ItemGroup>
```

Add a reference to the library in your plugin class:

```csharp
using OTD.EnhancedOutputMode.Lib;
```

Make use of any of the 3 interfaces: `IGateFilter` (0.5.x), `IAuxFilter` (0.5.x) or `Initialize`.

Example for `IGateFilter`:

```csharp
public class MyPlugin : IFilter, IGateFilter
{
    public Vector2 Filter(Vector2 report)
    {
        return report;
    }

    public bool Pass(IDeviceReport report, ref ITabletReport tabletreport)
    {
        if (tabletreport.Pressure > 0)
        {
            // Affect the input in some way
            return true;
        }
        else
        {
            return false;
        }
    }

    public FilterStage FilterStage => FilterStage.PreTranspose;
}
```

Example for `IAuxFilter`:

```csharp
public class MyPlugin : IFilter, IAuxFilter
{
    public Vector2 Filter(Vector2 report)
    {
        return report;
    }

    public IAuxReport AuxFilter(IAuxReport report)
    {
        return report;
    }

    public FilterStage FilterStage => FilterStage.PreTranspose;
}
```

Note that you cannot prevent other binds from being triggered, you can mostly only make use of the extra, unused data in the reports, such as, a report from another plugin. (e.g. IWheelReport from the WheelAddon plugin of mine)

Also note that your plugin needs to be placed in the same directory as the existing OTD.EnhancedOutputMode, othewise, any references will not be recognized by this plugin.

For why this is necessary, see [Understanding AssemblyLoadContext](https://learn.microsoft.com/en-us/dotnet/core/dependency-loading/understanding-assemblyloadcontext#how-are-dynamic-dependencies-isolated) for further info.

PS: A workaround could work by loading OTD.EnhancedOutputMode into the default context, instead of this plugin's, but it would currently require some jank code, and for this plugin to be loaded before any others.

See [OpenTabletDriver#3587](https://github.com/OpenTabletDriver/OpenTabletDriver/issues/3587) for more information.

