# Test results (2026-11-30)

Raw reports of the test runs and measurements cited in the Önálló laboratórium
report (`BFK4J4_Onlab2.docx`, section 2.4).

| File | Content |
|---|---|
| `2026-11-30-backend.trx` | xUnit run of `PlayVia.Tests` (Visual Studio TRX format): 539 test cases, 535 passed, 4 skipped, 0 failed, 5 min 3 s. The skipped ones are opt-in: three long Minecraft integration tests and the lifecycle measurement. |
| `2026-11-30-frontend-vitest.txt` | Vitest run of `PlayVia.React`: 9 files, 55 tests, all passed. |
| `2026-11-30-lifecycle-measurements.jsonl` | Output of `DockerLifecycleMeasurements`: environment, durations per operation and run, idle resource samples, volume and image size. |
| `2026-11-30-lifecycle-measurements.png` | The chart drawn from the measurements (median, individual runs, min–max). |

Environment: AMD Ryzen 7 3700X, Docker Desktop 28.3.3 on WSL2 (16 vCPU, 7.7 GiB),
.NET 10, the development container of this repository.

## Reproducing

```bash
# Backend (Docker integration tests run when Docker is available)
dotnet test src/PlayVia/PlayVia.Tests --logger "trx;LogFileName=backend.trx"

# Frontend
cd src/PlayVia/PlayVia.React && npx vitest run --reporter=verbose

# Lifecycle measurement (about 15 minutes; removes and downloads the
# itzg/minecraft-server image for the cold runs)
PLAYVIA_RUN_MEASUREMENTS=1 PLAYVIA_MEASURE_WARM=5 PLAYVIA_MEASURE_COLD=3 \
PLAYVIA_MEASUREMENTS_OUT=measurements.jsonl \
dotnet test src/PlayVia/PlayVia.Tests --filter "FullyQualifiedName~DockerLifecycleMeasurements"
```
