import argparse
import os
import pathlib
import re
import subprocess
import sys
import time
import uuid


def main() -> None:
    parser = argparse.ArgumentParser(description="Run the isolated Graph 1 synthetic test.")
    parser.add_argument("--model", choices=("fake", "live", "local"), default="fake")
    parser.add_argument("--dataset", choices=("synthetic", "po"), default="synthetic")
    args = parser.parse_args()
    if args.dataset == "po" and args.model != "local":
        parser.error("The PO dataset test requires --model local.")
    root = pathlib.Path(__file__).resolve().parent.parent
    python = root / "src" / "PlannerAgent" / ".venv" / "Scripts" / "python.exe"
    if not python.is_file():
        raise RuntimeError("Create the PlannerAgent .venv and install its dev dependencies first.")

    subprocess.run(
        ["docker", "info", "--format", "{{.ServerVersion}}"], check=True, stdout=subprocess.DEVNULL
    )
    password = uuid.uuid4().hex
    container_id = subprocess.check_output(
        [
            "docker",
            "run",
            "-d",
            "--rm",
            "-p",
            "127.0.0.1::5672",
            "-e",
            "RABBITMQ_DEFAULT_USER=graph1_synthetic",
            "-e",
            f"RABBITMQ_DEFAULT_PASS={password}",
            "-e",
            "RABBITMQ_SERVER_ADDITIONAL_ERL_ARGS=+S 2:2",
            "rabbitmq:4-alpine",
        ],
        text=True,
    ).strip()
    try:
        for _ in range(60):
            logs = subprocess.run(
                ["docker", "logs", container_id], text=True, capture_output=True, check=True
            )
            if "Server startup complete" in logs.stdout + logs.stderr:
                break
            time.sleep(1)
        else:
            raise RuntimeError("The temporary RabbitMQ container did not become ready.")

        binding = subprocess.check_output(["docker", "port", container_id, "5672/tcp"], text=True)
        match = re.fullmatch(r"127\.0\.0\.1:(\d+)\s*", binding)
        if match is None:
            raise RuntimeError("Could not determine the loopback RabbitMQ port.")
        env = os.environ.copy()
        env["GRAPH1_E2E_AMQP_URL"] = (
            f"amqp://graph1_synthetic:{password}@127.0.0.1:{match.group(1)}/"
        )
        env["GRAPH1_E2E_PYTHON"] = str(python)
        env["GRAPH1_E2E_MODEL"] = "live" if args.model == "local" else args.model
        env["GRAPH1_E2E_LOCAL"] = "1" if args.model == "local" else "0"
        env["GRAPH1_E2E_PO_DATASET"] = "1" if args.dataset == "po" else "0"
        subprocess.run(
            [
                "dotnet",
                "test",
                "--no-build",
                "--filter",
                "FullyQualifiedName~Feature4Graph1FullIntegrationTests",
            ],
            cwd=root,
            env=env,
            check=True,
        )
    finally:
        subprocess.run(["docker", "stop", container_id], check=True, stdout=subprocess.DEVNULL)


if __name__ == "__main__":
    try:
        main()
    except subprocess.CalledProcessError as error:
        print(
            f"Graph 1 synthetic test failed: command exited with code {error.returncode}.",
            file=sys.stderr,
        )
        sys.exit(1)
    except (OSError, RuntimeError) as error:
        print(f"Graph 1 synthetic test failed: {error}", file=sys.stderr)
        sys.exit(1)
