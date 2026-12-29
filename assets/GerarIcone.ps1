# Desenho vetorial do Vigia. Só é necessário executar ao mudar a arte.
using namespace System.Windows
using namespace System.Windows.Media
using namespace System.Windows.Media.Imaging
using namespace System.IO

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore,WindowsBase

function New-VigiaFrame([int]$size,[hashtable]$palette) {
    $visual = [DrawingVisual]::new()
    $dc = $visual.RenderOpen()
    $dc.PushTransform([ScaleTransform]::new($size/128.0,$size/128.0))
    function Paint-Shape([string]$path,[string]$top,[string]$bottom) {
        if ($palette.ContainsKey($top)) { $top=$palette[$top] }
        if ($bottom -and $palette.ContainsKey($bottom)) { $bottom=$palette[$bottom] }
        $brush = if ($bottom) {
            [LinearGradientBrush]::new([Color]$top,[Color]$bottom,90.0)
        } else { [SolidColorBrush]::new([Color]$top) }
        $dc.DrawGeometry($brush,$null,[Geometry]::Parse($path))
    }
    function Paint-Disc([double]$x,[double]$y,[double]$r,[string]$color) {
        $dc.DrawEllipse([SolidColorBrush]::new([Color]$color),$null,[Point]::new($x,$y),$r,$r)
    }
    # Escudo com orelhas de coruja. A silhueta escura separa a borda de fundos claros.
    Paint-Shape 'M1,5 Q0,0 6,2 L31,13 Q64,-3 97,13 L122,2 Q128,0 127,5 L120,44 C125,86 107,104 64,127 C21,104 3,86 8,44 Z' '#09172F' '#061225'
    Paint-Shape 'M24,20 Q64,-3 104,20 L64,55 Z' '#254361' '#0A1E38'
    Paint-Shape 'M11,46 C8,80 19,100 64,123 C109,100 120,80 117,46 L103,65 L64,97 L25,65 Z' '#23D9D3' '#3577FE'
    Paint-Shape 'M13,34 L64,54 L115,34 C109,77 101,86 64,109 C27,86 19,77 13,34 Z' '#071328' '#0F2E4D'
    if ($size -ge 32) {
        Paint-Shape 'M29,83 L64,101 L99,83 L64,112 Z' '#0C213C' '#061126'
        Paint-Shape 'M22,18 Q64,-4 106,18 L96,19 Q64,6 32,19 Z' '#5798BE' '#27496B'
    }
    # Olhos maiores nos tamanhos usados na barra de título e na barra de tarefas.
    foreach ($mirror in 1,-1) {
        $dc.PushTransform([ScaleTransform]::new($mirror,1,64,0))
        if ($size -le 24) {
            Paint-Shape 'M18,40 L57,54 C57,83 16,81 18,40 Z' '#FFE890' '#FFAA24'
            Paint-Disc 40 57 8 '#06152B'
        } else {
            Paint-Shape 'M20,42 L56,55 C56,80 19,79 20,42 Z' '#FFF49D' '#FF9C1B'
            Paint-Disc 40 56.5 8.4 '#08142A'
            if ($size -ge 40) { Paint-Disc 37 55 2.6 '#FFFFFF' }
        }
        # As sobrancelhas formam o V. Os planos menores desaparecem nas miniaturas.
        Paint-Shape 'M5,6 L48,24 Q60,29 64,43 L64,59 Q57,48 40,43 L12,34 Z' '#ACFFEC' '#1CD9C2'
        Paint-Shape 'M5,6 L37,35 L12,34 L18,59 L10,44 Z' '#53EDC3' '#1B9FC5'
        if ($size -ge 32) {
            Paint-Shape 'M5,6 L48,24 Q60,29 64,43 Q57,34 44,29 Z' '#E6FFFC' '#78FFE0'
            Paint-Shape 'M5,6 L42,37 Q58,43 64,59 Q57,48 40,43 L12,34 L37,35 Z' '#24C4B5' '#0A97BB'
        }
        $dc.Pop()
    }
    Paint-Shape 'M53,72 L64,61 L75,72 L64,91 Z' '#E0FFFF' '#45F4DC'
    if ($size -ge 32) { Paint-Shape 'M64,61 L75,72 L64,91 Z' '#5DF8DF' '#1496BF' }
    $dc.Pop()
    $dc.Close()
    $bitmap = [RenderTargetBitmap]::new($size,$size,96,96,[PixelFormats]::Pbgra32)
    $bitmap.Render($visual)
    # O Icon.ToBitmap do .NET Framework espera um DIB nas miniaturas do WinForms.
    if ($size -le 64) {
        $bgra = [FormatConvertedBitmap]::new($bitmap,[PixelFormats]::Bgra32,$null,0)
        $stride = 4*$size
        $pixels = [byte[]]::new($stride*$size)
        $bgra.CopyPixels($pixels,$stride,0)
        $maskStride = 4*[int][Math]::Ceiling($size/32.0)
        $mask = [byte[]]::new($maskStride*$size)
        $dib = [MemoryStream]::new()
        $out = [BinaryWriter]::new($dib)
        try {
            # BITMAPINFOHEADER. A altura inclui os planos de cores e de máscara.
            foreach ($field in 40,$size,(2*$size),0x200001,0,$pixels.Length,0,0,0,0) { $out.Write([int]$field) }
            for ($row=0; $row -lt $size; $row++) {
                $offset = ($size-1-$row)*$stride
                $out.Write($pixels,$offset,$stride)
                for ($x=0; $x -lt $size; $x++) {
                    if (!$pixels[$offset+4*$x+3]) {
                        $index = $row*$maskStride+($x -shr 3)
                        $mask[$index] = $mask[$index] -bor (128 -shr ($x%8))
                    }
                }
            }
            $out.Write($mask)
            return ,$dib.ToArray()
        } finally { $out.Dispose() }
    }
    $encoder = [PngBitmapEncoder]::new()
    $encoder.Frames.Add([BitmapFrame]::Create($bitmap))
    $stream = [MemoryStream]::new()
    try { $encoder.Save($stream); return ,$stream.ToArray() }
    finally { $stream.Dispose() }
}

function Write-VigiaIcon([string]$name,[hashtable]$palette) {
    # O diretório ICO aponta para uma imagem transparente por resolução.
    $sizes = 16,20,24,32,40,48,64,96,128,256
    $frames = foreach ($size in $sizes) { New-VigiaFrame $size $palette }
    $buffer = [MemoryStream]::new()
    $writer = [BinaryWriter]::new($buffer)
    try {
        $writer.Write([uint16]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]$sizes.Count)
        $offset = 6+16*$sizes.Count
        for ($i=0; $i -lt $sizes.Count; $i++) {
            $n = [byte]($sizes[$i]%256)
            $writer.Write([byte[]]@($n,$n,0,0))
            $writer.Write([uint16]1)
            $writer.Write([uint16]32)
            $writer.Write([int]$frames[$i].Length)
            $writer.Write([int]$offset)
            $offset += $frames[$i].Length
        }
        foreach ($frame in $frames) { $writer.Write([byte[]]$frame) }
        [File]::WriteAllBytes((Join-Path $PSScriptRoot $name),$buffer.ToArray())
    } finally { $writer.Dispose() }
}

# O arquivo e o cabeçalho mantêm a marca original. Só o ícone da janela indica o estado.
Write-VigiaIcon 'vigia.ico' @{}
Write-VigiaIcon 'ligado.ico' @{
    '#23D9D3'='#50FFD7'; '#3577FE'='#00BD87'; '#5798BE'='#66FBD8'; '#27496B'='#04847C'
    '#FFE890'='#EFFFFF'; '#FFAA24'='#37FFB4'; '#FFF49D'='#EFFFFF'; '#FF9C1B'='#37FFB4'
    '#ACFFEC'='#8DFFDB'; '#1CD9C2'='#00E887'; '#1B9FC5'='#00B899'; '#0A97BB'='#009483'
    '#071328'='#041D24'; '#0F2E4D'='#075552'; '#254361'='#107568'; '#1496BF'='#05A984'
}
Write-VigiaIcon 'desligado.ico' @{
    '#23D9D3'='#FFB43B'; '#3577FE'='#F3630A'; '#5798BE'='#FFC664'; '#27496B'='#BB5414'
    '#ACFFEC'='#FFE296'; '#1CD9C2'='#FF950D'; '#53EDC3'='#FFB42D'; '#1B9FC5'='#EE6206'
    '#E6FFFC'='#FFF0BD'; '#78FFE0'='#FFC055'; '#24C4B5'='#FF9C0B'; '#0A97BB'='#CA4607'
    '#E0FFFF'='#FFF1CD'; '#45F4DC'='#FFC03C'; '#5DF8DF'='#FFD259'; '#1496BF'='#FF8408'
    '#071328'='#301919'; '#0F2E4D'='#632E15'; '#254361'='#9A501C'; '#0A1E38'='#3C1D16'
}
Write-VigiaIcon 'aguardando.ico' @{
    '#23D9D3'='#CE93FF'; '#3577FE'='#864BFF'; '#5798BE'='#DAACFF'; '#27496B'='#6E37D8'
    '#FFE890'='#FFFFFF'; '#FFAA24'='#D2ADFF'; '#FFF49D'='#FFFFFF'; '#FF9C1B'='#CC97FF'
    '#ACFFEC'='#F0CDFF'; '#1CD9C2'='#BD68FF'; '#53EDC3'='#EA8AFF'; '#1B9FC5'='#7234DA'
    '#E6FFFC'='#FDEDFF'; '#78FFE0'='#EDBAFF'; '#24C4B5'='#A242FF'; '#0A97BB'='#7730D9'
    '#E0FFFF'='#FFFFFF'; '#45F4DC'='#CA9DFF'; '#5DF8DF'='#CB94FF'; '#1496BF'='#8754E8'
    '#071328'='#1B0C36'; '#0F2E4D'='#47215E'; '#254361'='#5D368D'; '#0A1E38'='#210D44'
}
