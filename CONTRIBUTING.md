# Contributing to Burn Quarter (`project-w`)

Burn Quarter 클라이언트(`project-w`)에 코드·번역·3D 모델·이펙트·문서로 기여해 주시는 모든 분을 환영합니다.

## 1. 라이선스 구조

이 저장소는 **코드**와 **아트·모델·세계관 에셋**에 서로 다른 라이선스를 적용합니다.

| 대상 | 라이선스 |
| --- | --- |
| 클라이언트 소스 코드 (`*.cs`, `*.gd`, `*.gdshader`, `tests/`, `locale/` 등) | [Apache License 2.0](LICENSE) |
| 3D 모델·텍스처·초상화·이미지·합성 효과음·모델/SFX 생성 스크립트·세계관 문서 | [CC BY-NC-SA 4.0](LICENSE-ASSETS) |
| CC0 외부 효과음 원본 (`audio/sfx/CREDITS.md` 명시) | CC0 1.0 |

## 2. 기여자 권리 및 프로젝트 사용 권한 (Contributor License Terms)

기여자 본인이 직접 만든 코드나 3D 모델·에셋의 **저작권은 기여자 본인에게 그대로 남습니다.** (저작권 양도가 아니며, 본인이 만든 모델·코드는 포트폴리오나 다른 프로젝트에 상업적 용도를 포함해 자유롭게 사용하실 수 있습니다.)

다만 Burn Quarter의 향후 배포(상용 출시 포함) 과정에서 라이선스 충돌이 생기지 않도록, 이 저장소에 Pull Request 또는 기여물을 제출함으로써 기여자는 다음 사항에 동의하게 됩니다:

1. **본인 권리 확인**: 제출하는 코드·모델·텍스처·음원은 기여자 본인이 직접 제작했거나, 본 라이선스로 제출할 수 있는 적법한 권리가 있는 저작물입니다.
2. **공개 라이선스 적용**:
   - 코드 기여물은 **Apache License 2.0**으로 공개됩니다.
   - 모델·아트·에셋 기여물은 저장소 내에서 **CC BY-NC-SA 4.0**으로 공개됩니다.
3. **Burn Quarter 프로젝트 비독점 사용권**: 기여자는 프로젝트 유지관리자(`shin1244`)에게 제출한 기여물(3D 모델·에셋 수정본 및 신규 제작물 포함)을 **Burn Quarter의 배포·운영(상업적 배포, 플랫폼 스토어 출시, 홍보 포함)**에 영구적·전 세계적·비독점적·무상으로 사용·수정·배포할 수 있는 권리를 부여합니다.

> By submitting a Pull Request or other contribution to this repository, you confirm that you have the right to submit it, agree that code contributions are licensed under Apache-2.0 and asset contributions under CC BY-NC-SA 4.0, and grant the project maintainer (`shin1244`) a perpetual, worldwide, non-exclusive, royalty-free license to use, modify, and distribute your contribution as part of Burn Quarter (including commercial releases). You retain full copyright over your own original work.

## 3. 작업 방법 및 규칙

- 브랜치·커밋·테스트 규칙은 [AGENTS.md](AGENTS.md)를 따릅니다.
- 3D 모델·재질·색상·이펙트를 만들거나 고칠 때는 [아트 디렉션](docs/art-direction.md)을 먼저 확인해 주세요.
- 게임 규칙과 밸런스 수치는 비공개 서버가 결정합니다. 클라이언트 PR에는 서버 없이 동작하는 표시·연출·UI·모델·입력·번역·테스트 개선을 담아 주세요.
- PR을 올리기 전에 아래 검사를 확인합니다:
  ```bash
  dotnet build "Project W.csproj"
  dotnet build "Project W.csproj" -c ExportRelease
  python -B tests/test_watch_snapshot.py
  ```
