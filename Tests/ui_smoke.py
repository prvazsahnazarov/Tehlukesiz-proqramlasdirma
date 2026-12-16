import json,pathlib,os
from playwright.sync_api import sync_playwright,expect
root=pathlib.Path(__file__).resolve().parent.parent
out=root/'TestResults/UI'; out.mkdir(parents=True,exist_ok=True)
import subprocess
raw=subprocess.check_output(['dotnet','user-secrets','list','--project',str(root/'Api/Api.csproj')],text=True)
secrets=dict(line.split(' = ',1) for line in raw.splitlines() if ' = ' in line)
checks=[]
def passed(x):
 checks.append(x);print("PASS "+x,flush=True)
with sync_playwright() as p:
 browser=p.chromium.launch(executable_path=os.getenv('EMR_UI_BROWSER') or None,headless=True,args=['--no-sandbox','--disable-dev-shm-usage'])
 ctx=browser.new_context(ignore_https_errors=True,viewport={'width':1440,'height':960})
 page=ctx.new_page()
 page.on('pageerror',lambda e:print('PAGE ERROR '+str(e),flush=True))
 errors=[]
 page.on('console',lambda m:errors.append(m.text) if m.type=='error' and 'Failed to load resource' not in m.text else None)
 base='https://localhost:7043/'
 res=page.goto(base);expect(page.get_by_role('heading',name='Xoş gəlmisiniz',exact=True)).to_be_visible();assert res.status==200
 assert 'frame-ancestors' in res.headers.get('content-security-policy','')
 page.screenshot(path=str(out/'01-login.png'),full_page=True);passed('Real HTTPS server serves UI with CSP')
 def signin(user):
  page.locator('#login-user').fill(user);page.locator('#login-password').fill(secrets['EMR_SEED_'+user.upper()]);page.get_by_role('button',name='Sistemə daxil ol').click();expect(page.locator('#page h1')).to_have_text('İcmal',timeout=15000);expect(page.locator('#profile-name')).to_have_text(user)
 def signout():
  page.locator('[data-action=logout]').click();expect(page.locator('#login')).to_be_visible(timeout=10000);expect(page.locator('#page')).to_be_empty()
 def nav(view):
  page.locator('[data-view='+view+']').click();expect(page.locator('#page .loading')).not_to_be_visible(timeout=15000)
 signin('registrar');passed('Registrar login and role navigation')
 page.locator('[data-action=new-patient]').first.click();import uuid; patient='Nigar Demo '+uuid.uuid4().hex[:8]; page.locator('#fullName').fill(patient);page.locator('#phone').fill('0501234567');page.get_by_role('button',name='Qeydiyyata al').click();expect(page.locator('#modal')).not_to_be_visible();expect(page.get_by_text(patient,exact=True)).to_be_visible(timeout=15000);passed('Registrar creates patient through UI')
 row=page.locator('tr').filter(has_text=patient);pid=row.locator('[data-action=copy]').get_attribute('data-id');assert pid
 row.locator('[data-action=assign]').click();expect(page.locator('#doctorId')).to_be_visible();page.locator('#doctorId').select_option(label='doctor_a');page.get_by_role('button',name='Təyin et',exact=True).click();expect(page.locator('#modal')).not_to_be_visible();expect(page.get_by_text(patient,exact=True)).to_be_visible(timeout=10000);passed('Registrar assigns doctor through API')
 nav('overview');page.screenshot(path=str(out/'02-registrar.png'),full_page=True)
 signout();passed('Logout clears UI patient content')
 signin('doctor_a');nav('patients');expect(page.get_by_text(patient,exact=True)).to_be_visible();page.locator('tr').filter(has_text=patient).locator('[data-action=records]').click();expect(page.get_by_role('heading',name='Müayinə tarixçəsi')).to_be_visible();page.locator('[data-action=new-record]').click();page.locator('#diagnosis').fill('DEMO-DIAGNOSIS');page.locator('#result').fill('DEMO-RESULT');page.get_by_role('button',name='Qeydi saxla').click();expect(page.get_by_text('DEMO-DIAGNOSIS',exact=True)).to_be_visible(timeout=15000);passed('Assigned doctor creates and reads clinical record')
 page.screenshot(path=str(out/'03-doctor.png'),full_page=True)
 signout();signin('doctor_b');nav('patients');expect(page.get_by_text(patient,exact=True)).not_to_be_visible();passed('Other doctor patient list excludes assigned patient')
 nav('security');page.locator('#test-type').select_option('records');page.locator('#test-id').fill(pid);page.get_by_role('button',name='Sorğunu göndər').click();expect(page.locator('#security-result')).to_contain_text('403');passed('Real direct IDOR probe returns 403')
 page.screenshot(path=str(out/'04-idor.png'),full_page=True)
 page.locator('#test-type').select_option('anonymous');page.get_by_role('button',name='Sorğunu göndər').click();expect(page.locator('#security-result')).to_contain_text('401');passed('Anonymous API probe returns 401')
 signout();signin('admin');nav('users');page.locator('[data-action=new-user]').click();import uuid
 account='ui_demo_'+uuid.uuid4().hex[:10]
 page.locator('#username').fill(account);page.locator('#password').fill('Synthetic-pass-123456');page.locator('#role').select_option('registrar');page.get_by_role('button',name='Hesab yarat').click();expect(page.get_by_text(account,exact=True)).to_be_visible(timeout=15000);passed('Admin creates account via UI')
 page.screenshot(path=str(out/'05-admin.png'),full_page=True)
 signout();signin('auditor');nav('audit');page.locator('[data-action=verify]').click();expect(page.locator('.metric')).to_contain_text(['Görünən hadisələr','Rədd / xəta','HMAC bütövlüyü']);expect(page.get_by_text('Bütöv',exact=True)).to_be_visible(timeout=10000);passed('Auditor sees real events and HMAC intact')
 page.locator('#audit-filter').select_option('bad');expect(page.locator('#audit-table')).to_contain_text('403');passed('Audit filter shows denied events')
 page.screenshot(path=str(out/'06-auditor.png'),full_page=True)
 # 390px mobile navigation
 page.set_viewport_size({'width':390,'height':844})
 page.locator('#menu-toggle').click();expect(page.locator('#sidebar')).to_be_visible();page.locator('[data-view=overview]').click();expect(page.locator('#page h1')).to_have_text('İcmal');assert page.evaluate('document.documentElement.scrollWidth <= innerWidth');passed('390px responsive navigation, no document overflow')
 page.screenshot(path=str(out/'07-mobile.png'),full_page=True)
 assert not errors,errors
 passed('No browser console script/CSP errors')
 signout();browser.close()
print(f'{len(checks)} UI checks passed.',flush=True)
