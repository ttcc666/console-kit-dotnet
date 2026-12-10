# 按 .NET 的配置键规则展平 JSON，再以本地配置覆盖基础配置中的同名路径。
"""Read the same strictly JSON configuration files as the application."""
import json
from pathlib import Path

DEFAULT = Path(__file__).resolve().parents[1] / "Server"

def load(directory=DEFAULT):
    """读取基础配置并用可选的 appsettings.Local.json 按键覆盖。

    Args:
        directory: 存放基础及本地配置的目录。

    Returns:
        采用小写冒号路径的配置字典。

    Raises:
        ValueError: 单个配置文件内存在大小写归一化后的重复路径。
    """
    directory = Path(directory)
    def read(path):
        """解析单个 UTF-8 JSON 配置文件，把数组下标和嵌套对象统一展开为键。

        Args:
            path: 待读取的 JSON 配置文件路径。

        Returns:
            该文件所有叶节点的扁平键值映射。

        Raises:
            ValueError: JSON 无法解析，或展开后出现重复路径。
        """
        values = {}
        def flatten(prefix, node):
            """递归访问配置树，将叶节点以小写冒号路径写入当前文件的结果字典。

            Args:
                prefix: 当前节点的冒号分隔配置路径。
                node: 当前待展开的 JSON 值。

            Raises:
                ValueError: 当前叶节点与同一文件的既有配置路径冲突。
            """
            if isinstance(node, (dict, list)):
                children = node.items() if isinstance(node, dict) else enumerate(node)
                for key, child in children:
                    flatten(f"{prefix}:{key}" if prefix else str(key), child)
            else:
                # 路径大小写与 .NET 配置一致，后加载的本地文件才能覆盖同一项。
                key = prefix.lower()
                if key in values:
                    raise ValueError(f"Duplicate configuration path: {prefix}")
                values[key] = node
        flatten("", json.loads(path.read_text(encoding="utf-8-sig")))
        return values

    cfg=read(directory/"appsettings.json")
    local=directory/"appsettings.Local.json"
    if local.is_file():cfg.update(read(local))
    return cfg
