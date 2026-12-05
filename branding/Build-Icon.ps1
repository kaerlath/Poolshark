# Rebuild the Poolshark "Fin & Eight" repository mark using Windows GDI+.
param([Parameter(Mandatory=$true)][string]$Destination)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
function C([string]$hex) { [Drawing.ColorTranslator]::FromHtml($hex) }
function Brush([string]$hex) { [Drawing.SolidBrush]::new((C $hex)) }
function Pen([string]$hex,[float]$width) { [Drawing.Pen]::new((C $hex),$width) }
function Round([float]$x,[float]$y,[float]$w,[float]$h,[float]$r) {
    $p=[Drawing.Drawing2D.GraphicsPath]::new()
    $d=2*$r
    $p.AddArc($x,$y,$d,$d,180,90); $p.AddArc($x+$w-$d,$y,$d,$d,270,90)
    $p.AddArc($x+$w-$d,$y+$h-$d,$d,$d,0,90); $p.AddArc($x,$y+$h-$d,$d,$d,90,90)
    $p.CloseFigure(); return $p
}
$bmp=[Drawing.Bitmap]::new(512,512,[Drawing.Imaging.PixelFormat]::Format32bppArgb)
$g=[Drawing.Graphics]::FromImage($bmp)
$g.SmoothingMode=[Drawing.Drawing2D.SmoothingMode]::AntiAlias
$g.Clear([Drawing.Color]::Transparent)
$r=[Drawing.Rectangle]::new(0,0,512,512)
$outer=Round 8 8 496 496 90
$frame=[Drawing.Drawing2D.LinearGradientBrush]::new($r,(C '#464033'),(C '#151811'),45)
$g.FillPath($frame,$outer)
$edge=Round 23 23 466 466 76
$g.DrawPath((Pen '#BE9658' 3),$edge)
$felt=Round 31 31 450 450 68
$green=[Drawing.Drawing2D.LinearGradientBrush]::new($r,(C '#28685A'),(C '#0D322B'),65)
$g.FillPath($green,$felt)
$line=Round 44 44 424 424 57
$g.DrawPath((Pen '#518174' 1.5),$line)
# Quiet sweep under the fin, intentionally broad enough for a store icon.
$wake=[Drawing.Drawing2D.GraphicsPath]::new()
$wake.AddBezier(79,339,143,367,183,375,239,350)
$wake.AddBezier(239,350,312,318,357,356,417,333)
$wake.AddBezier(417,333,353,376,295,347,247,373)
$wake.AddBezier(247,373,185,407,120,381,79,339)
$wake.CloseFigure()
$g.FillPath((Brush '#75B3A0'),$wake)
# Single bold brass shark-fin silhouette.
$fin=[Drawing.Drawing2D.GraphicsPath]::new()
$fin.AddBezier(83,306,153,280,186,214,221,143)
$fin.AddBezier(221,143,250,84,283,68,315,67)
$fin.AddBezier(315,67,281,120,281,179,302,226)
$fin.AddBezier(302,226,316,254,338,269,360,273)
$fin.AddBezier(360,273,290,276,264,287,218,310)
$fin.AddBezier(218,310,173,333,117,329,83,306)
$fin.CloseFigure()
$brass=[Drawing.Drawing2D.LinearGradientBrush]::new($r,(C '#FFF0AE'),(C '#AC6D32'),65)
$g.FillPath($brass,$fin)
$g.DrawPath((Pen '#F3D589' 2),$fin)
# Eight ball overlaps the wake. Its ivory spot is drawn as geometry, not a font.
$g.FillEllipse((Brush '#092018'),235,243,186,188)
$ball=[Drawing.Rectangle]::new(231,232,190,190)
$black=[Drawing.Drawing2D.LinearGradientBrush]::new($ball,(C '#414849'),(C '#111719'),70)
$g.FillEllipse($black,$ball)
$g.DrawEllipse((Pen '#D7AE68' 4),$ball)
$g.FillEllipse((Brush '#EDDFC0'),278,272,92,92)
$g.DrawEllipse((Pen '#FBF0D5' 2),278,272,92,92)
$g.FillEllipse((Brush '#222927'),307,288,34,31)
$g.FillEllipse((Brush '#222927'),305,314,38,34)
$g.FillEllipse((Brush '#EDDFC0'),316,296,16,14)
$g.FillEllipse((Brush '#EDDFC0'),315,322,18,17)
$g.DrawArc((Pen '#838B84' 3),247,247,150,148,199,51)
$g.Dispose()
$bmp.Save($Destination,[Drawing.Imaging.ImageFormat]::Png)
$bmp.Dispose()
