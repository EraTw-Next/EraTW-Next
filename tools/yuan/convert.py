"""Offline production export of the pinned Yuan encoder. No player inputs or network."""
from __future__ import annotations

import argparse
import hashlib
from importlib.metadata import version
import json
import os
from pathlib import Path
import shutil
import tempfile

ROOT = Path(__file__).resolve().parent
REVISION = "fb4ab1ed9d3447b64c79e305c8913340327668b5"
SOURCE = "https://huggingface.co/IEITYuan/Yuan-embedding-2.0-zh/tree/" + REVISION
OPSET = 17
MODEL = "yuan-zh.int8.onnx"


def sha(path: Path) -> str:
    with path.open("rb") as f:
        return hashlib.file_digest(f, "sha256").hexdigest()


def check_source(source: Path) -> None:
    for line in (ROOT / "source.sha256").read_text("ascii").splitlines():
        expected, name = line.split()
        path = source / name
        if path.is_symlink() or sha(path) != expected:
            raise ValueError(f"Wrong Yuan revision or damaged asset: {name}")


def export(source: Path, fp32: Path) -> None:
    import torch
    from sentence_transformers import SentenceTransformer

    if fp32.exists():
        raise FileExistsError(fp32)
    model = SentenceTransformer(str(source), device="cpu", local_files_only=True,
                                model_kwargs={"attn_implementation": "eager", "use_safetensors": True})
    # The frozen 1_Pooling is mean-only, include_prompt=true. Keep both
    # special tokens in the mask exactly as SentenceTransformer.encode does.
    class Encoder(torch.nn.Module):
        def __init__(self):
            super().__init__()
            self.bert = model[0].auto_model
            self.projection = model[2].linear  # identity activation, with bias

        def forward(self, input_ids, attention_mask):
            sequence = self.bert(input_ids=input_ids, attention_mask=attention_mask,
                                 token_type_ids=torch.zeros_like(input_ids), return_dict=False)[0]
            weights = attention_mask.unsqueeze(-1).to(sequence.dtype)
            mean = (sequence * weights).sum(dim=1) / weights.sum(dim=1).clamp_min(1e-9)
            return torch.nn.functional.normalize(self.projection(mean), p=2, dim=1)

    # Trace shapes only. No query or host history is embedded in the graph.
    ids = torch.tensor([[101, 100, 102], [101, 102, 0]], dtype=torch.long)
    axes = {0: "batch", 1: "sequence"}
    with torch.inference_mode():
        torch.onnx.export(Encoder().eval(), (ids, (ids != 0).long()), str(fp32),
                          input_names=["input_ids", "attention_mask"], output_names=["embedding"],
                          dynamic_axes={"input_ids": axes, "attention_mask": axes, "embedding": {0: "batch"}},
                          opset_version=OPSET, do_constant_folding=True, dynamo=False, external_data=False)


def quantize(source: Path, fp32: Path, destination: Path) -> None:
    import onnx
    from onnxruntime.quantization import QuantType, quantize_dynamic

    pinned = json.loads((ROOT / "manifest.json").read_bytes())
    if sha(fp32) != pinned["fp32_sha256"]:
        raise ValueError("Unexpected FP32 graph. Check the exporter, dependencies and pinned input.")
    # Only the six constant projections per transformer block. Attention
    # products, embeddings, masked pooling, final biased Gemm and L2 stay FP32.
    # ORT first rewrites Gemm as MatMul + Add, transposing its FP32 weight.
    # Select the transformer weights positively, before that rewrite.
    original = onnx.load(fp32).graph
    constants = {w.name for w in original.initializer}
    selected = [n.name for n in original.node if n.op_type == "MatMul" and "/encoder/layer." in n.name
                and n.input[1] in constants]
    if len(selected) != 24 * 6:
        raise ValueError("Unexpected number of constant BERT projections")
    del original
    if destination.exists():
        raise FileExistsError(destination)
    destination.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=destination.parent) as work:
        folder = Path(work) / "yuan"
        folder.mkdir()
        output = folder / MODEL
        quantize_dynamic(fp32, output, op_types_to_quantize=["MatMul"], nodes_to_quantize=selected, per_channel=True,
                         weight_type=QuantType.QInt8, extra_options={"MatMulConstBOnly": True})
        onnx.checker.check_model(str(output))
        graph = onnx.load(output).graph
        mats = [n for n in graph.node if n.op_type == "MatMulInteger"]
        tensors = {w.name: w for w in graph.initializer}
        if (len(mats) != 24 * 6 or any("/encoder/layer." not in n.name for n in mats)
                or not any(n.op_type == "MatMul" and "projection.weight" in n.input for n in graph.node)
                or not any(n.op_type == "Add" and "projection.bias" in n.input for n in graph.node)
                or not any(n.op_type == "ReduceL2" for n in graph.node)):
            raise ValueError("Unexpected transformer quantization or missing projection / normalization")
        for name, shape in (("projection.weight", [1024, 1792]), ("projection.bias", [1792])):
            if list(tensors[name].dims) != shape or tensors[name].data_type != onnx.TensorProto.FLOAT:
                raise ValueError("Projection must stay FP32, including its bias")
        for path in (source / "vocab.txt", source / "tokenizer.json", source / "tokenizer_config.json",
                     source / "special_tokens_map.json", ROOT / "source.sha256", ROOT / "LICENSE-Apache-2.0.txt",
                     ROOT / "NOTICE.txt"):
            shutil.copyfile(path, folder / path.name)
        meta = {
            "source": SOURCE, "revision": REVISION, "license": "Apache-2.0",
            "runtime": "ONNX Runtime CPU", "opset": OPSET, "dimension": 1792, "max_tokens": 512,
            "transform": "24 BERT blocks, 144 dynamic U8/S8 MatMul, per-channel, full range",
            "head": "FP32 masked mean, Linear(1024,1792,bias=True), L2",
            "fp32_sha256": pinned["fp32_sha256"],
            "tools": {name: version(name) for name in ("torch", "transformers", "sentence-transformers",
                        "onnx", "onnxruntime", "numpy", "safetensors", "tokenizers", "protobuf")},
            "files": {p.name: {"bytes": p.stat().st_size, "sha256": sha(p)} for p in sorted(folder.iterdir())},
        }
        if meta != pinned:
            raise ValueError("The payload differs from the pinned distribution. Check the toolchain and hashes.")
        (folder / "manifest.json").write_text(json.dumps(meta, indent=2) + "\n", encoding="utf-8", newline="\n")
        print(json.dumps(meta, indent=2))
        folder.rename(destination)


if __name__ == "__main__":
    os.environ.update(HF_HUB_OFFLINE="1", TRANSFORMERS_OFFLINE="1")
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("stage", choices=("export", "quantize"))
    parser.add_argument("source", type=Path, help="pinned local safetensors directory")
    parser.add_argument("fp32", type=Path, help="intermediate graph outside version control")
    parser.add_argument("--output", type=Path, help="new distribution asset directory")
    args = parser.parse_args()
    check_source(args.source)
    if args.stage == "export":
        export(args.source.resolve(), args.fp32)
    elif args.output is not None:
        quantize(args.source, args.fp32, args.output)
    else:
        parser.error("quantize needs --output")
