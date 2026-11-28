# PhysicsRangeExtender
This is a KSP mod based on a piece of code written by BahamutoD for BDArmory and improved by myself. 

Basically it extends game physics range(1)! This will allow you to switch between vessel that are far away or even to see an orbital station from a flying plane.

(1) This mod allows to extended the physics range but it will not prevent the consecuences of doing it. 

You might experience some of the following effects when the range is extended > 100 km: vessel shaking, lights flickering, phatom forces, landed vessels colliding with the ground, etc.




## Build

Build with the .NET SDK and the managed assemblies from the KSP or Retooled player
you want to target. Set `KSP_MANAGED_DIR` to its `KSP_x64_Data/Managed` directory,
or pass `-p:KspManagedDir=<path>` to MSBuild.

```powershell
$env:KSP_MANAGED_DIR = 'C:\Games\KSP-Retooled\KSP_x64_Data\Managed'
dotnet build PhysicsRangeExtender/PhysicsRangeExtender.sln -c Release
```

Copy `PhysicsRangeExtender/Distribution/GameData/PhysicsRangeExtender` into the
player's `GameData` directory, then replace its `Plugins/PhysicsRangeExtender.dll`
with `PhysicsRangeExtender/bin/Release/net472/PhysicsRangeExtender.dll`. When
updating an existing installation, keep its `settings.cfg` if you want to retain
your settings.
