Add-Type -AssemblyName System.Drawing
New-Item -ItemType Directory -Force -Path 'E:/Game/WorldBox.God.Simulator/Mods/全文明种族版中文名v2.0（风格切换版）手机可用/_probe' | Out-Null
function Crop($src,$dst,$x,$y,$w,$h,$scale){
  $img=[System.Drawing.Image]::FromFile($src)
  $bmp=New-Object System.Drawing.Bitmap ([int]($w*$scale)),([int]($h*$scale))
  $g=[System.Drawing.Graphics]::FromImage($bmp)
  $g.InterpolationMode=[System.Drawing.Drawing2D.InterpolationMode]::NearestNeighbor
  $g.PixelOffsetMode=[System.Drawing.Drawing2D.PixelOffsetMode]::Half
  $dstRect=New-Object System.Drawing.Rectangle 0,0,([int]($w*$scale)),([int]($h*$scale))
  $srcRect=New-Object System.Drawing.Rectangle $x,$y,$w,$h
  $g.DrawImage($img,$dstRect,$srcRect,[System.Drawing.GraphicsUnit]::Pixel)
  $bmp.Save($dst,[System.Drawing.Imaging.ImageFormat]::Png)
  $g.Dispose();$bmp.Dispose();$img.Dispose()
  Write-Output ($dst + " src=" + $img.Width + "x" + $img.Height)
}
Crop 'C:/Users/lz/.dsh/attachments/v1/objects/55/55c596259c28b7430e6d529f032433abd1c45cab1c58a881e1c7b4420b631e66' 'E:/Game/WorldBox.God.Simulator/Mods/全文明种族版中文名v2.0（风格切换版）手机可用/_probe\btn_zoom.png' 120 0 99 120 5
Crop 'C:/Users/lz/.dsh/attachments/v1/objects/fb/fb3376a3abe6cd0b09daf417d7c7c114a2ec05fecb23f85e4f566e4fd293b832' 'E:/Game/WorldBox.God.Simulator/Mods/全文明种族版中文名v2.0（风格切换版）手机可用/_probe\locate_zoom.png' 420 170 146 120 5
