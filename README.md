# nbod3d

![Overview](Readme/Overview.png)

`nbod3d` is a proof of concept for displaying interactive 3D graphics in Avalonia.

It combines:

- an Avalonia desktop shell
- a GPU-backed viewport
- a curved-space simulation model used to visualize motion, trails, future paths, and light rays

The project is meant as a compact demo of Avalonia UI, custom rendering, and the visual presentation of a space model where motion follows manipulated space rather than direct force lines.

## Run

Open `Source/nbod3d.sln` in Visual Studio and run the `nbod3d.App` project.

## Notes

- The viewport is interactive and intended as the main focus of the demo.
- The default scene is a stylized rose-shaped composition built from simulated bodies.
- The repository is a proof of concept for Avalonia.
