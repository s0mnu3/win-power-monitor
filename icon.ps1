Add-Type -AssemblyName System.Drawing
$bitmap=[System.Drawing.Bitmap]::new(64,64)
$g=[System.Drawing.Graphics]::FromImage($bitmap)
$g.SmoothingMode='AntiAlias'
$bg=[System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(0,133,112))
$g.FillEllipse($bg,1,1,62,62)
$g.FillPolygon([System.Drawing.Brushes]::White,[System.Drawing.Point[]]@(
  [System.Drawing.Point]::new(37,7),[System.Drawing.Point]::new(14,36),
  [System.Drawing.Point]::new(29,36),[System.Drawing.Point]::new(26,57),
  [System.Drawing.Point]::new(50,27),[System.Drawing.Point]::new(35,27)))
$icon=[System.Drawing.Icon]::FromHandle($bitmap.GetHicon())
$file=[System.IO.File]::Create((Join-Path $PSScriptRoot 'watt.ico'))
$icon.Save($file)
$file.Dispose()
$icon.Dispose()
$bg.Dispose()
$g.Dispose()
$bitmap.Dispose()
