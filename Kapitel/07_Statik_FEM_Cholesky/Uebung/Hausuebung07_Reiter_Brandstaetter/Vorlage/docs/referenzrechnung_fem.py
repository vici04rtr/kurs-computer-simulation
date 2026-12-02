"""Unabhängige NumPy-Referenzrechnung (gleiche Geometrie/Querschnitte/Lastverteilung wie die C#-Engine)."""
import numpy as np
E = 210e9
D, T = 0.08, 0.005
A_T = np.pi/4*(D**2-(D-2*T)**2)
I_T = np.pi/64*(D**4-(D-2*T)**4)

class M:
    def __init__(s): s.nodes=[]; s.el=[]; s.fix=set(); s.f=None   # el: (i,j,EA-E,A,I)

def assemble(m):
    n=2*len(m.nodes); K=np.zeros((n,n))
    for (i,j,Ea,A,I) in m.el:
        xi,yi=m.nodes[i]; xj,yj=m.nodes[j]; L=np.hypot(xj-xi,yj-yi); c=(xj-xi)/L; s=(yj-yi)/L
        nn=np.array([[c*c,c*s],[c*s,s*s]]); k=Ea*A/L
        d=[2*i,2*i+1,2*j,2*j+1]; K[np.ix_(d,d)]+=k*np.block([[nn,-nn],[-nn,nn]])
    return K

def solve(m):
    K=assemble(m); n=K.shape[0]
    p=sorted(m.fix); f=[d for d in range(n) if d not in m.fix]
    Kff=K[np.ix_(f,f)]; Kpf=K[np.ix_(p,f)]
    Lc=np.linalg.cholesky(Kff)
    uf=np.linalg.solve(Lc.T,np.linalg.solve(Lc,m.f[f]))
    u=np.zeros(n); u[f]=uf; R=dict(zip(p,Kpf@uf)); N=[]
    for (i,j,Ea,A,I) in m.el:
        xi,yi=m.nodes[i]; xj,yj=m.nodes[j]; L=np.hypot(xj-xi,yj-yi); c=(xj-xi)/L; s=(yj-yi)/L
        N.append(Ea*A*(c*(u[2*j]-u[2*i])+s*(u[2*j+1]-u[2*i+1]))/L)
    tot=m.f.copy()
    for d,v in R.items(): tot[d]+=v
    return u,R,np.array(N),tot[0::2].sum(),tot[1::2].sum()

def pivot_ratio(m):
    K=assemble(m); n=K.shape[0]; f=[d for d in range(n) if d not in m.fix]
    d=np.diag(np.linalg.cholesky(K[np.ix_(f,f)])); return d.min()/d.max()

def stage1(F=-10e3, singular=False):
    m=M(); m.nodes=[(0,0),(4,0),(2,2)]; A=1e-4
    m.el=[(0,2,E,A,0),(1,2,E,A,0),(0,1,E,A,0)]; m.fix={1,3} if singular else {0,1,3}
    m.f=np.zeros(6); m.f[5]=F; return m

def cant(F=-10e3, singular=False):
    m=M(); m.nodes=[(0,0),(0,2),(2,0),(2,2),(4,0)]; A=1e-4
    pairs=[(0,2),(2,4),(1,3),(0,1),(2,3),(1,2),(3,4)]
    m.el=[(a,b,E,A,0) for a,b in pairs]; m.fix={0,1} if singular else {0,1,2}
    m.f=np.zeros(10); m.f[9]=F; return m

PAN,DX,H=8,3.0,3.0
def crane():
    m=M(); m.nodes=[(i*DX,0) for i in range(PAN+1)]+[(i*DX,H) for i in range(PAN+1)]
    el=[(i,i+1) for i in range(PAN)]+[(PAN+1+i,PAN+2+i) for i in range(PAN)]+[(i,PAN+1+i) for i in range(PAN+1)]
    for i in range(PAN): el.append((PAN+1+i,i+1) if i<PAN//2 else (i,PAN+2+i))
    m.el=[(a,b,E,A_T,I_T) for a,b in el]; m.fix={0,1,2*PAN+1}; m.f=np.zeros(2*len(m.nodes)); return m

def load(m,x,F):
    m.f[:]=0; x=min(max(x,0),24); i=min(int(x//DX),PAN-1); xi=(x-i*DX)/DX
    m.f[2*(PAN+1+i)+1]+=-abs(F)*(1-xi) if F>0 else F*(1-xi)
    m.f[2*(PAN+2+i)+1]+=-abs(F)*xi if F>0 else F*xi

def euler(m,k):
    a,b,Ea,A,I=m.el[k]; xi,yi=m.nodes[a]; xj,yj=m.nodes[b]; L=np.hypot(xj-xi,yj-yi)
    return np.pi**2*Ea*I/L**2
