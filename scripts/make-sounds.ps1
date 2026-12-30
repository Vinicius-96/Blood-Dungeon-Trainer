# Creates the five sounds of the trainer from plain sine waves (44.1 kHz, mono, 16 bits).
$root = Resolve-Path "$PSScriptRoot\.."; $rate = 44100
# Each note: start (s), frequency (Hz), length of the decay (s), strength.
$sounds = [ordered]@{
    Connected    = 0.75, @((0.00, 659.26, 0.13, 0.8), (0.09, 880.00, 0.13, 0.9), (0.18, 1108.73, 0.22, 1.0))
    Disconnected = 0.70, @((0.00, 880.00, 0.13, 1.0), (0.11, 554.37, 0.22, 0.9))
    ModOn        = 0.30, @((0.00, 880.00, 0.05, 0.8), (0.055, 1318.51, 0.08, 1.0))
    ModOff       = 0.30, @((0.00, 987.77, 0.05, 0.9), (0.055, 659.26, 0.08, 0.9))
    Reset        = 0.60, @((0.00, 1318.51, 0.05, 0.8), (0.05, 1108.73, 0.05, 0.8), (0.10, 880.00, 0.05, 0.8), (0.15, 659.26, 0.05, 0.8), (0.24, 880.00, 0.14, 1.0))
}
foreach ($name in $sounds.Keys) {
    $length, $notes = $sounds[$name]; $count = [int]($length * $rate); $wave = [double[]]::new($count)
    foreach ($note in $notes) {
        $start, $hz, $decay, $strength = $note
        for ($i = [int]($start * $rate); $i -lt $count; $i++) {
            $t = $i / $rate - $start; $w = 2 * [Math]::PI * $hz * $t
            $wave[$i] += $strength * [Math]::Min(1, $t / 0.004) * [Math]::Exp(-$t / $decay) * ([Math]::Sin($w) + 0.18 * [Math]::Sin(2 * $w) + 0.05 * [Math]::Sin(3 * $w))
        }
    }
    $peak = 0.0; foreach ($v in $wave) { $peak = [Math]::Max($peak, [Math]::Abs($v)) }
    $file = [IO.MemoryStream]::new(); $w = [IO.BinaryWriter]::new($file); $ascii = [Text.Encoding]::ASCII
    $w.Write($ascii.GetBytes('RIFF')); $w.Write([int](36 + 2 * $count)); $w.Write($ascii.GetBytes('WAVEfmt ')); $w.Write(16)
    $w.Write([int16]1); $w.Write([int16]1); $w.Write($rate); $w.Write(2 * $rate); $w.Write([int16]2); $w.Write([int16]16)
    $w.Write($ascii.GetBytes('data')); $w.Write([int](2 * $count))
    for ($i = 0; $i -lt $count; $i++) {
        $fade = [Math]::Min(1, ($count - 1 - $i) / (0.03 * $rate)) # ends in silence, without a click
        $w.Write([int16][Math]::Round(32767 * 0.35 * $fade * $wave[$i] / $peak))
    }
    [IO.File]::WriteAllBytes("$root\src\UI\Assets\Sounds\$name.wav", $file.ToArray())
}
