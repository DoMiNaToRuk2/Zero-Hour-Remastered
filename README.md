# Clean-computer check of ZeroHourRemastered-Setup.exe

This branch holds the source code of the Zero Hour Remastered setup (version 1.0.7) and one job. The job builds the setup from
this source on GitHub's own computer, downloads the public setup from the 1.0.7 release and compares the two, byte by byte.
The C# compiler writes a build time and a random build number into every file it makes; those two are set equal first.
The result is under Actions. Source code licence: GPL-3.
