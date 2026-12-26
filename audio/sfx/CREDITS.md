# 효과음 출처

모두 [CC0 1.0](https://creativecommons.org/publicdomain/zero/1.0/) 퍼블릭 도메인 음원입니다. 출처 표기 의무는 없지만 다시 찾을 수 있게 적어 둡니다. 모든 파일은 모노 44.1kHz WAV로 바꾸고 끝을 짧게 페이드아웃했으며 크기를 비슷하게 맞췄습니다.

| 파일 | 원본 | 올린 사람 | 손질 |
| --- | --- | --- | --- |
| `hit-melee.wav` | [R09-01-Metal Door Slam.wav](https://freesound.org/s/483191/) | craigsmith | 미리듣기 mp3(128kbps)에서 철문이 닫히는 1.01~1.5초를 자름, 45Hz 아래 줄임 |
| `hit-ranged.wav` | [arrow_damage.wav](https://freesound.org/s/161098/) | braqoon | 앞 무음 자름 |
| `death-soldier.wav` | [Grunt1 - Death Pain.wav](https://freesound.org/s/416839/) | tonsil5 | 앞 무음 자름, 1초 |
| `death-machine.wav` | [METLImpt_Metal Resonant Deep Thud_SDFY_Metal Resonant.wav](https://freesound.org/s/697751/) | SoundDesignForYou | 앞 무음 자름, 1.5초 |
| `tribute-channel.wav` | [Sci-Fi Charge Up.wav](https://freesound.org/s/558679/) | Hemplock | 앞 무음 자름, 1.3초 |
| `tribute-break.wav` | [Glass Shatter 3](https://freesound.org/s/444136/) | lurpsis | 앞 무음 자름, 0.6초 |
| `ram-depart.wav` | [Steam Whistle.mp3](https://freesound.org/s/71778/) | Bidone | 앞 무음 자름, 3.2초 |
| `ram-impact.wav` | [Metal Boom](https://freesound.org/s/209772/) | Johnnyfarmer | 앞 무음 자름, 1.9초 |
| `panel-switch.wav` | [clockwork.wav](https://freesound.org/s/586150/) | ChemiCatz | 미리듣기 mp3(128kbps)에서 태엽 한 번 감는 0.29초를 자름, 2반음 내리고 저음 4dB 올림(0.33초) |
| `base-attack.wav` | [S06-04 Old mechanical police siren.wav](https://freesound.org/s/675700/) | craigsmith | 미리듣기 mp3(128kbps)에서 수동 사이렌이 올라가는 1.85~4.2초를 자름, 120Hz 아래 줄임 |
| `pilot-attack.wav` | [Ship Horn - Fog Horn - Cruise Ship Grand Princess](https://freesound.org/s/636075/) | coalcon | 미리듣기 mp3(128kbps)에서 이어지는 뱃고동을 0.4초와 0.75초로 잘라 두 번 울리게 붙임, 70Hz 아래 줄임 |
| `ping-danger.wav` | [alarm clock.aif](https://freesound.org/s/13613/) | hookhead | 미리듣기 mp3(128kbps)에서 울리는 중간 0.7초를 자름, 150Hz 아래 줄임 |
| `ping-attack.wav` | [Blacksmith Hammer](https://freesound.org/s/521972/) | Kastenfrosch | 미리듣기 mp3(128kbps)에서 앞 무음 자름, 50Hz 아래 줄임 |
| `ping-going.wav` | [Loose Classic Bike Bell, Double Ding 1](https://freesound.org/s/701038/) | manofham | 미리듣기 mp3(128kbps)에서 앞 0.95초, 200Hz 아래 줄임 |
| `ping-crate.wav` | [Wood Knocking](https://freesound.org/s/174635/) | altfuture | 미리듣기 mp3(128kbps)에서 두 번 두드린 소리를 0.2초 간격으로 붙임, 70Hz 아래 줄임 |
| `research-done.wav` | [Typewriter bell & carriage reset](https://freesound.org/s/345955/) | knufds | 미리듣기 mp3(128kbps)에서 종소리와 되돌림 소리 사이의 빈 시간을 줄여 1.7초로 붙임, 80Hz 아래 줄임 |
| `denied.wav` | [traditional stamp.wav](https://freesound.org/s/470710/) | I.fekry | 미리듣기 mp3(128kbps)에서 도장 찍는 0.36초를 자름, 60Hz 아래 줄임 |

구역 도구용 편집본도 위 CC0 녹음을 사용합니다. `zone-store`는 death-machine과 panel-switch를 짧게 겹쳤고, `zone-gather`는 hit-ranged의 첫 타격을 높낮이를 달리해 두 번 배치했습니다. `zone-erase`는 panel-switch 역재생과 짧은 정방향 소리를, `zone-tick`은 같은 녹음의 짧은 한 부분을 사용합니다.

건물이 무너지는 `building-fall`은 파일이 따로 없고 `death-machine.wav`를 낮고 느리게 냅니다.

`order-move-1.wav`·`order-move-2.wav`는 예전에 `tools/synth_sfx.py`로 합성한 소리입니다.
`taka-rebar.wav`·`taka-rebar-hit.wav`·`taka-mortar.wav`·`taka-mortar-hit.wav`는 `tools/sfx/build_taka_sfx.py`로 합성한 소리입니다.
`artillery-mobile.wav`·`artillery-mobile-hit.wav`·`artillery-siege.wav`·`artillery-siege-hit.wav`는 `tools/sfx/build_artillery_sfx.py`로 합성한 소리입니다.
`rammer-swing.wav`·`rammer-slam.wav`·`rammer-drop.wav`·`rammer-drop-hit.wav`는 `tools/sfx/build_rammer_sfx.py`로 합성한 소리입니다.
`ash-weld.wav`·`ash-crane-tether.wav`·`ash-deploy.wav`는 `tools/sfx/build_ash_sfx.py`로 합성한 소리입니다.
