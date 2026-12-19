$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[System.Text.UTF8Encoding]::new($false)
$beds=@($true,$false,$false,$false,$true,$false,$false,$false,$true)
$moves=$env:LUMEN_ARG_moves
if ($moves -notmatch '^[1-9]{1,64}$') {throw 'Use digits 1 to 9.'}
foreach($move in $moves.ToCharArray()){
  $slot=[int][string]$move-1
  for($i=0;$i -lt 9;$i++){
    $dy=[Math]::Abs([Math]::Floor($slot/3)-[Math]::Floor($i/3))
    $dx=[Math]::Abs(($slot%3)-($i%3))
    if(($dx+$dy) -le 1){$beds[$i]=!$beds[$i]}
  }
}
'Turn all nine beds green. Each move flips a cross.'
'Positions run from 1 in the top left to 9 in the bottom right.'
''
for($r=0;$r -lt 3;$r++){
  $line=for($col=0;$col -lt 3;$col++){
    if($beds[$r*3+$col]){[string][char]0x25cf}else{[string][char]0x25cb}
  }
  '   '+($line -join '     ')
}
''
if ($beds -contains $false) { 'Append another move and press Run.' }
else { 'The garden is blooming! Moves: '+$moves.Length }
