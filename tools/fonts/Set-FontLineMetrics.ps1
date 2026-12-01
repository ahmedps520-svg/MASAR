# Writes a copy of a TrueType font with new vertical line metrics (hhea and OS/2), and fixes the checksums.
#
# Why: Unity's legacy uGUI text takes the line height and the baseline from these metrics. Noto Sans Arabic
# declares ascender 1374 and descender -738 (2.11 em per line, room for stacked marks), so an Arabic label is
# about twice as tall as the same label in the Latin UI font (1.15 em) and every fixed-height row overflows.
# MASAR's UI copy sets 1000 / -500 (1.5 em). The glyphs are not changed.
# The SIL Open Font License 1.1 allows modified versions; Noto Sans Arabic declares no Reserved Font Name.
#
# Usage:
#   powershell -File tools/fonts/Set-FontLineMetrics.ps1 -Source NotoSansArabic-Regular.ttf -Target out.ttf -Ascender 1000 -Descender -500
param(
    [Parameter(Mandatory = $true)][string]$Source,
    [Parameter(Mandatory = $true)][string]$Target,
    [int]$Ascender = 1000,
    [int]$Descender = -500
)
$ErrorActionPreference = 'Stop'
Add-Type -TypeDefinition @"
using System; using System.IO; using System.Collections.Generic; using System.Text;
public static class FontMetricsEditor {
  static byte[] b;
  static uint U32(int o) { return (uint)((b[o] << 24) | (b[o + 1] << 16) | (b[o + 2] << 8) | b[o + 3]); }
  static void W16(int o, int v) { b[o] = (byte)((v >> 8) & 0xFF); b[o + 1] = (byte)(v & 0xFF); }
  static void W32(int o, uint v) { b[o] = (byte)(v >> 24); b[o + 1] = (byte)(v >> 16); b[o + 2] = (byte)(v >> 8); b[o + 3] = (byte)v; }
  static uint Sum(int off, int len) {
    uint s = 0; int end = off + ((len + 3) & ~3);
    for (int o = off; o < end; o += 4) {
      uint w = 0;
      for (int k = 0; k < 4; k++) w = (w << 8) | (o + k < b.Length && o + k < off + len ? b[o + k] : (byte)0);
      s += w;
    }
    return s;
  }
  public static string Run(string src, string dst, int asc, int desc) {
    b = File.ReadAllBytes(src);
    int n = (b[4] << 8) | b[5];
    var dir = new Dictionary<string, int>();
    for (int i = 0; i < n; i++) dir[Encoding.ASCII.GetString(b, 12 + 16 * i, 4)] = 12 + 16 * i;
    int hhea = (int)U32(dir["hhea"] + 8), os2 = (int)U32(dir["OS/2"] + 8), head = (int)U32(dir["head"] + 8);
    W16(hhea + 4, asc); W16(hhea + 6, desc); W16(hhea + 8, 0);                 // ascender, descender, lineGap
    W16(os2 + 68, asc); W16(os2 + 70, desc); W16(os2 + 72, 0);                 // sTypoAscender, sTypoDescender, sTypoLineGap
    W16(os2 + 74, asc); W16(os2 + 76, -desc);                                   // usWinAscent, usWinDescent
    W32(head + 8, 0);                                                           // checkSumAdjustment, recomputed below
    foreach (var kv in dir) {
      int rec = kv.Value;
      W32(rec + 4, Sum((int)U32(rec + 8), (int)U32(rec + 12)));
    }
    W32(head + 8, unchecked(0xB1B0AFBAu - Sum(0, b.Length)));
    File.WriteAllBytes(dst, b);
    return "hhea " + asc + " / " + desc + ", line " + (asc - desc) + " units";
  }
}
"@
[FontMetricsEditor]::Run((Resolve-Path $Source).Path, [System.IO.Path]::GetFullPath($Target), $Ascender, $Descender)
