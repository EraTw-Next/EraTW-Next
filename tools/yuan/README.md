# 内置 Yuan 中文向量模型

[IEITYuan/Yuan-embedding-2.0-zh](https://huggingface.co/IEITYuan/Yuan-embedding-2.0-zh/tree/fb4ab1ed9d3447b64c79e305c8913340327668b5) 固定到 `fb4ab1ed9d3447b64c79e305c8913340327668b5`。原件清单在 [source.sha256](source.sha256)，交付目录的文件名、字节数和摘要在 [manifest.json](manifest.json)。[许可全文](LICENSE-Apache-2.0.txt) 和 [修改声明](NOTICE.txt) 随模型交付。

## 还原构建资源

开发者将已核对的私有恢复包中的 `yuan/` 放到仓库的 `integrations/gemuera/media/`。使用分卷时先按归档内附说明在仓外拼接并校验。若无恢复包，按下节从官方原件生成同一目录。权重、FP32 中间图和下载缓存均不进 Git。

在仓库根目录对项目锁定的 gEmuera 工作副本执行现有 `python3 tools/compose_gemuera.py "$HOST"`，随后按现代宿主的常规方式还原 NuGet 并构建。合成器在写入前核对整个目录，输出 `"yuan": true` 时宿主资源位于 `Next/media/yuan/`，仅有一个 401,193,659 字节的 `yuan-zh.int8.onnx`。无此目录的源码构建仅可逐字检索。已有目录若缺件或校验失败则停止合成。不要把原件、转换环境或第二份权重放入宿主。

现有私有试开工具 `tools/stage_local_trial.py` 对引用 ONNX Runtime 的宿主检查 CPU 运行库和拷贝前后的模型。最终分发也须核对实际包内该目录、托管依赖、对应平台原生库及声明。私有试开目录的检查只涉及该目录。

## 从原件重建

转换采用 Linux x86-64、CPython 3.12.14、PyTorch CPU 和 [锁定依赖](requirements.txt)。在仓库根目录使用独立虚拟环境和一个新的仓外临时目录。以下联网步骤只获取构建依赖和官方公开模型。

```sh
export WORK="$(mktemp -d)"
python3.12 -m venv "$WORK/venv"
. "$WORK/venv/bin/activate"
python -m pip install --index-url https://download.pytorch.org/whl/cpu torch==2.8.0+cpu
python -m pip install -r tools/yuan/requirements.txt
python - <<'PY'
import os
from pathlib import Path
from huggingface_hub import snapshot_download
files = [line.split()[1] for line in Path("tools/yuan/source.sha256").read_text("ascii").splitlines()]
snapshot_download("IEITYuan/Yuan-embedding-2.0-zh",
                  revision="fb4ab1ed9d3447b64c79e305c8913340327668b5",
                  allow_patterns=files, local_dir=Path(os.environ["WORK"]) / "original")
PY
```

以下两步完全离线，使用独立进程控制峰值内存。目标图和目标目录必须尚不存在。转换器每次先校验 13 个源文件，量化时另核对 FP32 图、节点、投影和最终清单。发生差异时先核对环境与文件来源。

```sh
python tools/yuan/convert.py export "$WORK/original" "$WORK/yuan.fp32.onnx"
python tools/yuan/convert.py quantize "$WORK/original" "$WORK/yuan.fp32.onnx" \
  --output integrations/gemuera/media/yuan
```

## 推理约定

- ONNX opset 17。输入 `input_ids` 和 `attention_mask` 均为 INT64，形状为批量 × 序列。句段类型全零。输出 `embedding` 为批量 × 1792 的 FP32 单位向量。
- 只量化 BERT 24 层中每层的 6 个常量矩阵乘，激活动态 U8、权重逐通道 S8。注意力中的非常量乘积、掩码均值池化、带偏置的 1024 → 1792 投影和 L2 归一化保持 FP32。均值包含两个有效特殊标记，排除填充。原件参考使用官方 SentenceTransformer 的 `encode(normalize_embeddings=True)`。
- 玩家端仅用 C# 和本机 CPU。以冻结词表做 BERT WordPiece，先处理大小写敏感的特殊标记。每段最多 510 个正文词元，加首尾标记后不超过 512。按单段运行以免动态量化受同批其他文本影响。分段向量归回原事件，外发仍受角色授权及独立的聊天预算约束。
