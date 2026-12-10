# 用本地测试请求验证微信支付回调的处理结果。
"""Synthetic local integration test. Uses generated fake keys and never contacts a live provider."""
import pathlib as _pathlib, sys as _sys
_sys.path.insert(0,str(_pathlib.Path(__file__).resolve().parents[4]/"tests"))
from test_appsettings import run_app, start_app
import base64
import json
import os
import pathlib
import socket
import sqlite3
import subprocess
import tempfile
import time
import urllib.error
import urllib.request
from cryptography.hazmat.primitives import hashes, serialization
from cryptography.hazmat.primitives.asymmetric import padding, rsa
from cryptography.hazmat.primitives.ciphers.aead import AESGCM

root=pathlib.Path(__file__).resolve().parents[4]
dll=pathlib.Path(os.getenv("INTEGRATION_DLL",root/"Server/bin/Debug/net10.0/Server.dll"))
dotnet=os.getenv("DOTNET","dotnet")

def http(base,path,expected,data=None,headers=None):
    """向支付回调测试服务发送请求，读取正文前检查 HTTP 状态。

    Args:
        base: 测试服务的基础 URL。
        path: 相对于测试服务根地址的请求路径。
        expected: 预期的 HTTP 状态码。
        data: 要发送的请求体。
        headers: 要随请求发送的 HTTP 头。

    Returns:
        未经解码的响应字节。

    Raises:
        AssertionError: 实际 HTTP 状态不在本次请求的预期范围内。
    """
    r=urllib.request.Request(base+path,method="POST" if data is not None else "GET",data=data,headers=headers or {})
    try: response=urllib.request.urlopen(r,timeout=3)
    except urllib.error.HTTPError as e: response=e
    with response:
        assert response.status==expected,(path,response.status,response.read())
        return response.read()

def run():
    """启动独立支付测试实例，以签名通知核对回调验证、订单金额及重复投递行为。"""
    with tempfile.TemporaryDirectory() as tmp:
        tmp=pathlib.Path(tmp)
        key=rsa.generate_private_key(public_exponent=65537,key_size=2048)
        (tmp/"public.pem").write_bytes(key.public_key().public_bytes(serialization.Encoding.PEM,serialization.PublicFormat.SubjectPublicKeyInfo))
        aes_key=b"0123456789abcdef0123456789abcdef"
        with socket.socket() as s:
            s.bind(("127.0.0.1",0))
            port=s.getsockname()[1]
        base=f"http://127.0.0.1:{port}"
        app_id="wx1234567890abcdef"
        merchant="1900000000"
        key_id="PUB_KEY_ID_integrationTestOnly"
        env={"ASPNETCORE_ENVIRONMENT":"Development","ASPNETCORE_URLS":base,
             "Console__Db":str(tmp/"db.sqlite3"),"Console__KeyDirectory":str(tmp/"keys"),
             "WeChatPay__Enabled":"true","WeChatPay__AllowLivePrepay":"false","WeChatPay__AppId":app_id,
             "WeChatPay__MerchantId":merchant,"WeChatPay__PublicKeyId":key_id,
             "WeChatPay__ProviderPublicKeyPath":str(tmp/"public.pem"),"WeChatPay__ApiV3Key":aes_key.decode()}
        env.pop("ConnectionStrings__Postgres",None)
        with open(tmp/"http.log","w+") as log:
            server=start_app([dotnet,str(dll)],cwd=root/"Server",stdout=log,stderr=log,env=env)
            try:
                for i in range(100):
                    try:
                        assert json.loads(http(base,"/healthz",200))["status"]=="ok"
                        break
                    except (OSError,ValueError):time.sleep(.1)
                else:raise AssertionError("server did not start")
                document=json.loads(http(base,"/openapi/v1.json",200))
                assert document["openapi"].startswith("3.0")
                assert "/api/wechat/mini/login" in document["paths"] and "/webhooks/wechat-pay" in document["paths"]
                swagger=http(base,"/swagger/index.html",200).lower()
                assert b"swagger" in swagger and b"console kit" in swagger
                knife=http(base,"/knife4j/index.html",200).lower()
                assert b"knife4j" in knife
                assert json.loads(http(base,"/api/wechat/options",200))=={"mini":False,"oauth":False}
                with sqlite3.connect(tmp/"db.sqlite3") as c:
                    c.execute("insert into wechat_pay_intents (order_id,app_id,merchant_id,total,currency,intent_hash,status,created) values (?,?,?,?,?,?,?,?)",
                              ("SMOKE-order1",app_id,merchant,135,"CNY","fake-trusted-fixture","pending",int(time.time())))
                def envelope(event="event1",cents=135,order="SMOKE-order1"):
                    """将订单成功事件序列化为含 AES-GCM 加密资源的微信支付通知。

                    Args:
                        event: 支付通知的事件标识。
                        cents: 订单金额，单位为分。
                        order: 商户订单号。

                    Returns:
                        可直接签名和发送的 JSON 字节。
                    """
                    details={"out_trade_no":order,"transaction_id":"1000000001","appid":app_id,"mchid":merchant,
                             "trade_state":"SUCCESS","amount":{"total":cents,"currency":"CNY"}}
                    nonce=b"test-nonce12"
                    assert len(nonce)==12
                    encrypted=AESGCM(aes_key).encrypt(nonce,json.dumps(details).encode(),b"transaction")
                    return json.dumps({"id":event,"event_type":"TRANSACTION.SUCCESS","resource":{
                        "original_type":"transaction","algorithm":"AEAD_AES_256_GCM","nonce":nonce.decode(),
                        "associated_data":"transaction","ciphertext":base64.b64encode(encrypted).decode()}}).encode()
                def sign(raw,when=None):
                    """使用测试私钥对时间戳、随机串和通知原文签名。

                    Args:
                        raw: 待签名的原始通知字节。
                        when: 用作签名时间戳的秒数；省略时使用当前时间。

                    Returns:
                        发送回调所需的微信支付签名请求头。
                    """
                    timestamp=str(when if when is not None else int(time.time()))
                    nonce="not-real-provider-data"
                    prefix=(timestamp+"\n"+nonce+"\n").encode()
                    signature=key.sign(prefix+raw+b"\n",padding.PKCS1v15(),hashes.SHA256())
                    return {
                        "Content-Type":"application/json","Wechatpay-Timestamp":timestamp,"Wechatpay-Nonce":nonce,
                        "Wechatpay-Serial":key_id,"Wechatpay-Signature":base64.b64encode(signature).decode()}
                path="/webhooks/wechat-pay"
                raw=envelope()
                assert not http(base,path,204,raw,sign(raw))
                assert not http(base,path,204,raw,sign(raw))
                http(base,path,401,raw+b" ",sign(raw))
                http(base,path,401,raw,sign(raw,int(time.time())-360))
                wrong=envelope(event="event2",cents=136)
                http(base,path,422,wrong,sign(wrong))
                unknown=envelope(event="event3",order="SMOKE-missing")
                http(base,path,422,unknown,sign(unknown))
                with sqlite3.connect(tmp/"db.sqlite3") as c:
                    assert c.execute("select status,provider_id from wechat_pay_intents").fetchone()==("paid","1000000001")
                    assert c.execute("select count(*) from wechat_pay_callbacks").fetchone()==(1,)
                print("PASS: OpenAPI/Swagger/Knife4j, signed encrypted WeChat Pay callback, retransmission, tampered/stale rejection, trusted-amount/order reconciliation.")
            except BaseException:
                log.seek(0)
                print(log.read()[-6000:])
                raise
            finally:
                server.terminate()
                try:server.wait(timeout=6)
                except subprocess.TimeoutExpired:server.kill();server.wait()
if __name__=="__main__":
    run()
