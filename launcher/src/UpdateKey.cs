// Zero Hour Remastered launcher: the public key that signs updates (docs\AUTO_UPDATE.md).
//
// WRITTEN BY tools\new-update-key.ps1 on 2026-12-20 - do not edit by hand. The matching private key is
// assets-work\update_signing\zhr_update_private.xml (not in git; keep a backup). After a new key, rebuild the launcher
// (launcher\build.cmd) and the setup (installer\build.cmd compiles this file too: it signs the setup's download list).

namespace ZeroHourRemastered.Launcher
{
	public static class UpdateKey
	{
		/// <summary>RSA public key (RSAKeyValue XML: Modulus, Exponent) of the update signing key; "" = none.</summary>
		public const string PublicKeyXml = "<RSAKeyValue><Modulus>xQW4FV1/++uqcFialEhXVH8mwDSkdTa/E9z1pm9Wqu7udheYL0nF4vYY78AbThtKWdHGYlZivfvXZ5R1cJ+VNT8FqRwmXltjxpzieL7MPyrtYKcjm/IvdPAKeCJe7MjAYtJB80OX7sGYb8CWxxH3qkpi6RXVBvchizbu6XZp06iGq8WfJ6MzUUpAzktqUWN6XzAd+3GNTR9ocHz8tHvtNf1wlcjrbm+3zOAtboQB5ThoOspuMwacHjVAfM046ZeAqRdVNBO8mJA7fPfDcvHft2CvNZFhKTySgzA/Lx+HHpnR6aYVTX2dx9TEs4QGqWaaK09XgbOl9gT3KmXiEtAJdRJy30BBiBCmmd+5kkjT5V8QRmj/YxJI57zRYABaIQunv7V0Zecf3v9wH1CJmS3HM1ri1fTqa+81iPadOIPj7qtiRGBpxIE+Su2MLCLKm18ReaChmReMYE/a5ZLB6dgtJPttWffc/y3jSFxemw5yAugHhlXyS2hyWcwMUrDvS7wh</Modulus><Exponent>AQAB</Exponent></RSAKeyValue>";
	}
}