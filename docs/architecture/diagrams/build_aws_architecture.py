# -*- coding: utf-8 -*-
from xml.sax.saxutils import escape
cells = []
pos = {}   # id -> (absx, absy)

def esc(s): return escape(s, {'"': '&quot;'}).replace("\n", "&#xa;")

conts = []
def vertex(id, value, style, x, y, w, h, parent=None, cont=False):
    if parent is None:
        best = None
        for (cid, cx, cy, cw, ch) in conts:
            if x >= cx and y >= cy and x + w <= cx + cw and y + h <= cy + ch:
                if best is None or cw * ch < best[3] * best[4]:
                    best = (cid, cx, cy, cw, ch)
        parent = best[0] if best else None
    if cont: conts.append((id, x, y, w, h))
    px, py = pos[parent] if parent else (0, 0)
    pos[id] = (x, y)
    cells.append(f'<mxCell id="{id}" value="{esc(value)}" style="{style}" vertex="1" parent="{parent or 1}">'
                 f'<mxGeometry x="{x-px}" y="{y-py}" width="{w}" height="{h}" as="geometry"/></mxCell>')

def edge(id, src, tgt, label="", extra="", pts=None, dashed=False, color="#232F3E"):
    st = ("edgeStyle=orthogonalEdgeStyle;rounded=1;orthogonalLoop=1;jettySize=auto;html=1;strokeWidth=2;"
          f"strokeColor={color};fontSize=11;labelBackgroundColor=#ffffff;endArrow=block;endFill=1;"
          + ("dashed=1;" if dashed else "") + extra)
    g = '<mxGeometry relative="1" as="geometry"/>'
    if pts:
        g = '<mxGeometry relative="1" as="geometry"><Array as="points">' + "".join(
            f'<mxPoint x="{a}" y="{b}"/>' for a, b in pts) + '</Array></mxGeometry>'
    cells.append(f'<mxCell id="{id}" value="{esc(label)}" style="{st}" edge="1" parent="1" source="{src}" target="{tgt}">{g}</mxCell>')

def P(ex=None, ey=None, nx=None, ny=None):
    s = ""
    if ex is not None: s += f"exitX={ex};exitY={ey};exitDx=0;exitDy=0;"
    if nx is not None: s += f"entryX={nx};entryY={ny};entryDx=0;entryDy=0;"
    return s

PTS = "points=[[0,0,0],[0.25,0,0],[0.5,0,0],[0.75,0,0],[1,0,0],[0,1,0],[0.25,1,0],[0.5,1,0],[0.75,1,0],[1,1,0],[0,0.25,0],[0,0.5,0],[0,0.75,0],[1,0.25,0],[1,0.5,0],[1,0.75,0]];"
def icon(id, label, res, color, x, y, s=64, parent=None):
    st = (f"sketch=0;{PTS}outlineConnect=0;fontColor=#232F3E;fillColor={color};strokeColor=#ffffff;dashed=0;"
          "verticalLabelPosition=bottom;verticalAlign=top;align=center;html=1;fontSize=12;fontStyle=0;aspect=fixed;"
          f"shape=mxgraph.aws4.resourceIcon;resIcon=mxgraph.aws4.{res};")
    vertex(id, label, st, x, y, s, s, parent)

def pin(id, label, shape, color, x, y, s=64, parent=None):
    st = (f"sketch=0;outlineConnect=0;fontColor=#232F3E;gradientColor=none;fillColor={color};strokeColor=none;dashed=0;"
          "verticalLabelPosition=bottom;verticalAlign=top;align=center;html=1;fontSize=12;fontStyle=0;aspect=fixed;"
          f"pointerEvents=1;shape=mxgraph.aws4.{shape};")
    vertex(id, label, st, x, y, s, s, parent)

def group(id, label, grIcon, strokeColor, fontColor, x, y, w, h, parent=None, dashed=1, fill="none"):
    st = ("points=[[0,0],[0.25,0],[0.5,0],[0.75,0],[1,0],[1,0.25],[1,0.5],[1,0.75],[1,1],[0.75,1],[0.5,1],[0.25,1],[0,1],[0,0.75],[0,0.5],[0,0.25]];"
          f"outlineConnect=0;gradientColor=none;html=1;whiteSpace=wrap;fontSize=12;fontStyle=0;container=1;pointerEvents=0;collapsible=0;"
          f"recursiveResize=0;shape=mxgraph.aws4.group;grIcon=mxgraph.aws4.{grIcon};strokeColor={strokeColor};fillColor={fill};"
          f"verticalAlign=top;align=left;spacingLeft=30;fontColor={fontColor};dashed={dashed};")
    vertex(id, label, st, x, y, w, h, parent, cont=True)

def box(id, label, x, y, w, h, fill, stroke, parent=None, dashed=1, valign="top", font=12, bold=0):
    st = (f"rounded=1;arcSize=3;whiteSpace=wrap;html=1;fillColor={fill};strokeColor={stroke};dashed={dashed};"
          f"verticalAlign={valign};align=center;fontSize={font};fontStyle={bold};container=1;pointerEvents=0;collapsible=0;")
    vertex(id, label, st, x, y, w, h, parent, cont=(valign=="top"))

def note(id, text, x, y, w, h, align="left", font=11):
    st = f"text;html=1;whiteSpace=wrap;align={align};verticalAlign=top;fontSize={font};fontColor=#333333;spacing=4;"
    vertex(id, text, st, x, y, w, h)

L, ORG, PINK, RED, PURP, GREEN, TEAL = None, "#ED7100", "#E7157B", "#DD344C", "#8C4FFF", "#7AA116", "#01A88D"

# ---------- Title ----------
note("title", "<b style='font-size:18px'>JobAggregatorMVP - AWS Architecture (ap-southeast-1)</b><br/>Serverless: API Gateway, Lambda (.NET 8), SQS, S3, Bedrock (Nova Lite), RDS PostgreSQL, Cognito, CloudFront + S3",
     30, 5, 1100, 50)

# ---------- Outside: user and identity ----------
pin("user", "End user\n(Web browser)", "user", "#232F3D", 50, 400, 70)
icon("google", "Google Identity\n(OAuth / Sign-in)", "general", "#7D8998", 50, 760, 60)  # placeholder, replaced below
cells.pop(); pos.pop("google")
box("google", "<b>Google</b><br/>Sign-in (OIDC)", 30, 760, 120, 60, "#ffffff", "#666666", dashed=0, valign="middle")

# ---------- AWS Cloud / Region ----------
group("cloud", "AWS Cloud", "group_aws_cloud_alt", "#232F3E", "#232F3E", 180, 60, 1720, 1010, dashed=0)
group("region", "Region ap-southeast-1 (Singapore)", "group_region", "#00A4A6", "#147EBA", 200, 110, 1680, 940, dashed=1)

# left column: edge/entry services
icon("cf", "CloudFront\n(Angular SPA)", "cloudfront", PURP, 240, 130, 64)
pin("s3fe", "S3 Frontend\n(private)", "bucket", GREEN, 325, 130, 64)
icon("apigw", "API Gateway\n(REST, Regional)", "api_gateway", PINK, 240, 240, 64)
icon("apiws", "API Gateway\n(WebSocket)", "api_gateway", PINK, 240, 410, 64)
icon("cognito", "Amazon Cognito\nUser Pool + Google IdP", "cognito", RED, 240, 560, 64)

# VPC
group("vpc", "VPC (private networking for Lambda + RDS)", "group_vpc2", "#8C4FFF", "#8C4FFF", 400, 150, 820, 880, dashed=0)
group("priv", "Private subnet (app tier, multi-AZ)", "group_security_group", "#7AA116", "#248814", 420, 200, 560, 610, dashed=1)
box("lam", "<b>Lambda functions (.NET 8, one SAM package)</b>", 440, 240, 330, 560, "#FFF7E8", "#ED7100")
icon("fnapi", "UserApiFunction\n(ASP.NET Core, 30s)", "lambda", ORG, 490, 270, 78)
icon("fnwsc", "WebSocket\nConnect", "lambda", ORG, 490, 410, 78)
icon("fnwsd", "WebSocket\nDisconnect", "lambda", ORG, 640, 410, 78)
icon("fnfetch", "DataFetcherFunction\n(SQS, 300s)", "lambda", ORG, 490, 540, 78)
icon("fnai", "AIProcessorFunction\n(SQS, 900s)", "lambda", ORG, 490, 665, 78)
pin("vpce", "VPC endpoints\n(S3, SQS, Secrets,\nBedrock, KMS)", "endpoints", PURP, 830, 430, 64)

group("dbsub", "Private subnet (data tier)", "group_security_group", "#7AA116", "#248814", 420, 830, 560, 180, dashed=1)
icon("rds", "Amazon RDS for PostgreSQL\n(JobPosts, ScrapeRuns, users...)", "rds", "#C925D1", 640, 860, 78)

group("pub", "Public subnet", "group_security_group", "#248814", "#248814", 1000, 830, 200, 180, dashed=1)
pin("nat", "NAT Gateway", "nat_gateway", PURP, 1068, 870, 64)

# data plane outside VPC (regional services)
icon("evb", "EventBridge Scheduler\n(nightly background scrape, planned)", "eventbridge", PINK, 1270, 153, 64)
icon("sqs1", "ScrapingQueue\n(SQS)", "sqs", PINK, 1290, 340, 64)
icon("dlq1", "Scraping DLQ", "sqs", PINK, 1450, 340, 64)
icon("sqs2", "AIProcessingQueue\n(SQS)", "sqs", PINK, 1290, 620, 64)
icon("dlq2", "AI Processing DLQ", "sqs", PINK, 1450, 620, 64)
pin("s3raw", "S3 RawDataBucket\n(raw posts JSON)", "bucket", GREEN, 1650, 547, 64)
pin("s3cv", "S3 CvBucket\n(user CV, private)", "bucket", GREEN, 1650, 250, 64)
icon("bedrock", "Amazon Bedrock\nNova Lite (apac)", "bedrock", TEAL, 1650, 695, 64)

box("sec", "<b>Security &amp; Observability</b>", 1270, 840, 590, 190, "#FDEDEC", "#b85450")
icon("kms", "KMS\n(Gmail token key)", "key_management_service", RED, 1300, 880, 56)
icon("sm", "Secrets Manager\n(DB, Apify, OAuth)", "secrets_manager", RED, 1470, 880, 56)
icon("cw", "CloudWatch\n(Logs, Alarms)", "cloudwatch_2", PINK, 1640, 880, 56)

# ---------- Outside bottom: internet services ----------
box("apify", "<b>Apify</b><br/>Facebook Groups Scraper<br/>(external API)", 1010, 1120, 180, 70, "#ffffff", "#666666", dashed=0, valign="middle")
box("vl24", "<b>Vieclam24h</b><br/>(HTML / Next.js, direct scrape)", 1490, 1120, 200, 70, "#ffffff", "#666666", dashed=0, valign="middle")
box("gapi", "<b>Google APIs</b><br/>Gmail send (OAuth)", 1250, 1120, 170, 70, "#ffffff", "#666666", dashed=0, valign="middle")

# ---------- Edges ----------
edge("e_ua", "user", "cf", "1 HTTPS (SPA + /api)", P(0.5,0,0,0.5), pts=[(85,163)])
edge("e_cs", "cf", "s3fe", "OAC", P(1,0.5,0,0.5))
edge("e_uc", "user", "cognito", "2 Sign-in / JWT", P(0.5,1,0,0.5), pts=[(85,592)])
edge("e_ca", "cf", "apigw", "3 /api/* (REST + JWT)", P(0,0.5,0,0.5), pts=[(222,162),(222,272)])
edge("e_uw", "user", "apiws", "WebSocket", P(1,0.7,0,0.5))
edge("e_gc", "cognito", "google", "OIDC federation", P(0,0.8,0.5,0), pts=[(90,611)], dashed=True)
edge("e_ra", "apigw", "fnapi", "4 proxy (JWT checked in app)", P(1,0.5,0,0.5), pts=[(380,272),(380,309)])
edge("e_wc", "apiws", "fnwsc", "$connect", P(1,0.5,0,0.5))
edge("e_wd", "apiws", "fnwsd", "$disconnect", P(1,0.2,0.5,0), pts=[(360,423),(360,390),(679,390)])
edge("e_db", "lam", "rds", "SQL (EF Core / Npgsql)", P(0.5,1,0.5,0))
edge("e_q1", "fnapi", "sqs1", "5 SendMessage (RunId)", P(1,0.25,0,0.5), pts=[(1240,290),(1240,372)])
edge("e_s1", "sqs1", "fnfetch", "6 poll / invoke", P(0,0.8,1,0.3), pts=[(1240,391),(1240,563)])
edge("e_d1", "sqs1", "dlq1", "redrive", P(1,0.5,0,0.5), dashed=True)
edge("e_f3", "fnfetch", "s3raw", "7 save raw JSON (AI reads it in 9)", P(1,0.5,0,0.5))
edge("e_f2", "fnfetch", "sqs2", "8 enqueue (RawDataKey)", P(1,0.7,0,0.5), pts=[(1020,595),(1020,652)])
edge("e_s2", "sqs2", "fnai", "9 poll / invoke", P(0,0.8,1,0.3), pts=[(1240,671),(1240,688)])
edge("e_d2", "sqs2", "dlq2", "redrive", P(1,0.5,0,0.5), dashed=True)
edge("e_ai", "fnai", "bedrock", "10 InvokeModel (text + image)", P(1,0.8,0,0.5))
edge("e_cv", "fnapi", "s3cv", "CV upload / read", P(1,0.1,0,0.5), pts=[(1200,278),(1200,282)])
edge("e_ev", "evb", "fnfetch", "nightly schedule (planned)", P(0,0.5,1,0.1), pts=[(1100,185),(1100,548)], dashed=True)
edge("e_ws", "fnai", "apiws", "notify (ManageConnections)", P(0,0.5,0.5,1), pts=[(410,704),(410,530),(272,530)], dashed=True)
edge("e_nat", "fnfetch", "nat", "Apify / Vieclam24h", P(1,0.9,0,0.5), pts=[(990,610),(990,902)])
edge("e_n1", "nat", "apify", "HTTPS", P(0.5,1,0.5,0))
edge("e_n2", "nat", "gapi", "Gmail send", P(0.8,1,0.5,0), pts=[(1119,1070),(1340,1070)], dashed=True)
edge("e_n3", "nat", "vl24", "HTTPS", P(1,0.5,0.5,0), pts=[(1215,902),(1215,1095),(1590,1095)])
edge("e_sm", "vpc", "sec", "secrets / logs", P(1,0.9,0,0.3), dashed=True, color="#b85450")
# legend / notes
note("legend", "<b>Luồng chính</b><br/>"
     "<b>1-4</b> Người dùng mở SPA qua CloudFront (S3 riêng tư), đăng nhập Cognito (có thể qua Google), gọi REST API bằng JWT qua CloudFront (đường /api/* chuyển sang API Gateway rồi vào UserApiFunction).<br/>"
     "<b>5-6</b> UserApi ghi ScrapeRun vào RDS rồi gửi message vào ScrapingQueue; DataFetcher nhận message.<br/>"
     "<b>7</b> DataFetcher gọi Apify (Facebook) hoặc cào trực tiếp Vieclam24h, lưu JSON thô vào S3 RawDataBucket.<br/>"
     "<b>8-10</b> DataFetcher gửi khóa dữ liệu thô vào AIProcessingQueue; AIProcessor đọc S3, gọi Bedrock Nova Lite (text + ảnh banner), upsert JobPosts vào RDS rồi báo qua WebSocket.<br/>"
     "<b>DLQ</b> nhận message lỗi sau số lần thử lại. <b>KMS</b> mã hóa refresh token Gmail. <b>Nét đứt</b> là luồng phụ hoặc chưa triển khai (EventBridge lịch đêm kích hoạt DataFetcher; dọn tin hết hạn theo spec job-retention dự kiến dùng thêm CleanupFunction riêng).",
     30, 1120, 960, 150, font=11)

xml = ('<?xml version="1.0" encoding="UTF-8"?>\n<mxfile host="drawio" version="26.0.0"><diagram name="AWS Architecture" id="aws-arch">'
       '<mxGraphModel dx="1600" dy="900" grid="1" gridSize="10" guides="1" tooltips="1" connect="1" arrows="1" fold="1" page="1" '
       'pageScale="1" pageWidth="1950" pageHeight="1300" math="0" shadow="0"><root><mxCell id="0"/><mxCell id="1" parent="0"/>\n'
       + "\n".join(cells) + '\n</root></mxGraphModel></diagram></mxfile>')
import sys
open(sys.argv[1], "w", encoding="utf-8").write(xml)
print("ok", len(cells))







