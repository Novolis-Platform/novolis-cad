namespace Novolis.Cad.Raylib;

internal static class Shaders
{
    internal const string Vertex="""
        #version 330 core
        layout(location=0) in vec3 position;
        layout(location=1) in vec3 normal;
        layout(location=2) in vec3 base;
        layout(location=3) in vec2 uv;
        layout(location=4) in vec4 surface;
        layout(location=5) in vec4 extra;
        layout(location=6) in vec4 film;
        uniform vec3 eye,forwardDir,rightDir;
        uniform vec2 lens,clip;
        out vec3 p,n,c;
        out vec2 coord;
        out vec4 finish;
        out vec4 lobe;
        out vec4 glass;
        void main(){
            p=position-eye;
            float z=dot(p,forwardDir);
            gl_Position=vec4(lens*vec2(dot(p,rightDir),dot(p,cross(forwardDir,rightDir))),clip.x*z+clip.y,z);
            n=normal;c=base;coord=uv;finish=surface;lobe=extra;glass=film;
        }
        """;
    internal const string Material="""
        #version 330 core
        in vec3 p,n,c;
        in vec2 coord;
        in vec4 finish;
        in vec4 lobe;
        in vec4 glass;
        uniform sampler2D paint;
        uniform vec3 eye;
        layout(location=0) out vec4 pos;
        layout(location=1) out vec4 norm;
        layout(location=2) out vec4 albedo;
        layout(location=3) out vec4 coat;
        layout(location=4) out vec4 film;
        void main(){
            vec3 color=c;
            if(finish.w>.5){
                vec4 ink=texture(paint,coord);
                color=ink.rgb+(1.-ink.a)*c;
            }
            vec3 world=p+eye;
            float grain=glass.z,relief=glass.w;
            if(grain>.01){
                float nse=fract(sin(dot(world.xz,vec2(12.9898,78.233)))*43758.5453);
                color*=.90+.20*nse;
            }
            vec3 nn=n;
            if(relief>.001){
                float period=max(grain,1.)*.001;
                float hx=sin(world.x/period)*cos(world.z/period);
                float hz=cos(world.x/period)*sin(world.z/period);
                nn=normalize(nn+relief*.08*vec3(hx,0.,hz));
            }
            // Negative metalness tags anti-glare displays.
            pos=vec4(p,finish.w>2.5?-1.:finish.x);
            norm=vec4(dot(nn,p)>0.?-nn:nn,finish.y);
            albedo=vec4(color,finish.z);
            coat=lobe;
            film=glass;
        }
        """;
    internal const string Screen="""
        #version 330 core
        void main(){
            gl_Position=vec4(gl_VertexID==1?3.:-1.,gl_VertexID==2?3.:-1.,0.,1.);
        }
        """;
    internal const string Composite="""
        #version 330 core
        uniform sampler2D layer0,layer1,layer2,layer3,layer4;
        uniform vec3 lamp[48],tint[48],axis[48],side[48];
        uniform float layerId[48];
        uniform sampler2DArrayShadow depths;
        uniform sampler3D irradiance;
        uniform vec3 gridOrigin,gridExtent;
        uniform int count,enhanced,regions,sunLayer;
        uniform vec3 eye,mid[16],spanBox[16],bounce[16];
        uniform vec3 forwardDir,rightDir,sunDir,sunTint,skyColor,sunEye,sunAxis,sunSide;
        uniform vec2 lens,depthClip;
        uniform float sunWatts,skyStrength;
        uniform sampler2D skybox;
        uniform int useSkybox;
        vec3 skyAt(vec3 ray){
            if(useSkybox==0)return skyColor*max(skyStrength,.18);
            vec3 dir=normalize(ray);
            float u=atan(dir.z,dir.x)/6.2831853+.5;
            float v=asin(clamp(dir.y,-1.,1.))/3.14159265+.5;
            return texture(skybox,vec2(u,v)).rgb;
        }
        vec3 viewRay(){
            vec2 res=vec2(textureSize(layer0,0));
            vec2 ndc=(vec2(gl_FragCoord.xy)/res)*2.-1.;
            vec3 up=cross(forwardDir,rightDir);
            return normalize(forwardDir+rightDir*(ndc.x/lens.x)+up*(ndc.y/lens.y));
        }
        vec3 environment(vec3 start,vec3 ray,vec3 sky){
            vec3 up=cross(forwardDir,rightDir);
            float stepSize=.025;
            vec3 p=start;
            for(int i=0;i<36;i++){
                p+=ray*stepSize;
                stepSize*=1.12;
                float z=dot(p,forwardDir);
                if(z<.05)break;
                vec2 st=.5+.5*lens*vec2(dot(p,rightDir),dot(p,up))/z;
                vec2 edges=abs(st-.5);
                float edge=max(edges.x,edges.y);
                if(edge>=.5)break;
                vec3 q=texture(layer0,st).xyz;
                float behind=z-dot(q,forwardDir);
                if(behind>0. && behind<stepSize*1.6 && dot(texture(layer1,st).xyz,ray)<-.15){
                    vec4 diffuse=texture(layer2,st);
                    return mix(pow(diffuse.rgb,vec3(2.2))*(.6+diffuse.a),sky,smoothstep(.35,.5,edge));
                }
            }
            return skyAt(ray);
        }
        out vec4 frag;
        void main(){
            ivec2 pixel=ivec2(gl_FragCoord.xy);
            vec4 a=texelFetch(layer0,pixel,0),b=texelFetch(layer1,pixel,0),c=texelFetch(layer2,pixel,0);
            vec3 p=a.xyz,n=b.xyz,v=normalize(-p);
            if(dot(n,n)<.2){frag=vec4(skyAt(viewRay()),1);return;}
            bool display=a.w<0.;
            bool smoothed=b.w<0.;
            float metal=max(a.w,0.),rough=clamp(smoothed?-1.-b.w:b.w,.07,1.);
            vec4 lobe=texelFetch(layer3,pixel,0),film=texelFetch(layer4,pixel,0);
            float coat=clamp(lobe.x,0.,1.),sheen=clamp(lobe.y,0.,1.);
            float transmit=clamp(max(lobe.z,1.-lobe.w),0.,1.);
            float ior=max(film.x,1.),aniso=clamp(film.y,-1.,1.);
            vec3 base=pow(max(c.rgb,vec3(0)),vec3(2.2));
            if(enhanced==0){frag=vec4(c.rgb*(.56+.23*n.y+.2*max(dot(n,v),0.)),1);return;}
            float ao=0.;
            ivec2 extent=textureSize(layer0,0)-1;
            for(int i=0;i<24;i++){
                float t=float(i)+.5;
                vec2 delta=vec2(cos(t*2.4),sin(t*2.4))*t*clamp(5./length(p),.45,3.);
                vec3 d=texelFetch(layer0,clamp(pixel+ivec2(delta),ivec2(0),extent),0).xyz-p;
                float dist=length(d);
                ao+=max(0.,dot(d,n)-.004)/(dist+.001)*(1.-smoothstep(.08,.55,dist));
            }
            float occlusion=clamp(1.-ao*.129,.22,1.);
            vec3 dif=vec3(0.);
            for(int j=0;j<regions;j++){
                vec3 d=spanBox[j]-abs(eye+p-mid[j]);
                float weight=smoothstep(-.23,.23,min(d.x,min(d.y,d.z)));
                dif+=bounce[j]*weight*(.95+.22*n.y);
            }
            vec3 energy=texture(irradiance,(eye+p+.12*n-gridOrigin)/gridExtent).rgb;
            dif+=1.14*energy/(1.+.75*energy);
            dif+=skyColor*skyStrength*(.42+.58*max(n.y,0.));
            vec3 spec=vec3(0.);
            float power=(2./(rough*rough)-1.)*(1.-.45*abs(aniso));
            vec3 sun=normalize(sunDir);
            float sunNl=max(dot(n,sun),0.);
            if(sunWatts>0. && sunNl>0.){
                float vis=1.;
                if(sunLayer>=0){
                    vec3 d=sunEye-p;
                    float z=dot(-d,sunAxis);
                    if(z>.02){
                        vec2 uv=.5-.115*vec2(dot(d,sunSide),dot(d,cross(sunAxis,sunSide)))/z;
                        float edge=max(abs(uv.x-.5),abs(uv.y-.5));
                        if(edge<.5){
                            float ref=depthClip.x-depthClip.y/z-.0008;
                            vis=texture(depths,vec4(uv,float(sunLayer),ref));
                            vis*=1.-smoothstep(.4,.5,edge);
                        }
                    }
                }
                vec3 light=sunTint*sunWatts*.18*vis;
                dif+=sunNl*light;
                spec+=light*sunNl*pow(max(dot(normalize(v+sun),n),0.),power)*(power+2.)*.09;
            }
            for(int i=0;i<count;i++){
                vec3 d=lamp[i]-p;
                float dd=dot(d,d);
                vec3 l=normalize(d);
                float z=dot(-d,axis[i]);
                if(z<.02 || dd>10000.)continue;
                vec2 uv=.5-.115*vec2(dot(d,side[i]),dot(d,cross(axis[i],side[i])))/z;
                float edge=max(abs(uv.x-.5),abs(uv.y-.5));
                if(edge>=.5)continue;
                // Offset along the receiving plane's normal by one shadow texel.
                // Each filter tap compares against its own intersection with the plane.
                vec3 up=cross(axis[i],side[i]);
                float plane=max(0.,dot(d,n)-max(.001,z*(smoothed?.01:.001)));
                if(plane<=.001)continue;
                float vis=0.;
                for(int k=0;k<8;k++){
                    float theta=float(k)*2.4;
                    vec2 tap=vec2(cos(theta),sin(theta))*sqrt(float(k))*.0016;
                    float resolution=float(textureSize(depths,0).x);
                    vec2 samplePoint=(floor((uv+tap)*resolution)+.5)/resolution;
                    vec2 xy=(samplePoint-.5)/.115;
                    vec3 ray=axis[i]+side[i]*xy.x+up*xy.y;
                    float denom=-dot(ray,n);
                    float ref=depthClip.x-depthClip.y*max(denom,.0)/plane;
                    vis+=texture(depths,vec4(samplePoint,layerId[i],ref))*.125;
                }
                vec3 light=tint[i]*sqrt(max(0.,dot(-l,axis[i])))*.13/(.48+dd)*(.018+.982*vis)*(1.-smoothstep(.4,.5,edge));
                float nl=max(dot(l,n),0.);
                dif+=nl*light;
                float h=max(dot(normalize(v+l),n),0.);
                spec+=light*nl*pow(h,power)*(power+2.)*.09;
            }
            vec3 reflection=reflect(-v,n);
            vec3 ambient=useSkybox==1?skyAt(reflection)*.55:skyColor*skyStrength*(.35+.65*smoothstep(-.1,.7,reflection.y));
            if(metal>.5 || rough<.3)ambient=mix(ambient,environment(p+n*.025,reflection,ambient),.58);
            // Rough dielectric finishes scatter the environment over a wider lobe.
            ambient*=1.-.83*(1.-metal)*smoothstep(.32,.78,rough);
            float dielectric=pow((ior-1.)/(ior+1.),2.);
            vec3 fresnel=mix(vec3(dielectric),base,metal);
            spec+=coat*pow(max(dot(normalize(v+vec3(0.,1.,0.)),n),0.),64.)*.28;
            float rim=pow(1.-max(dot(n,v),0.),3.);
            // A matte optical coating suppresses incident glare, not emitted artwork.
            if(display){dif*=.10;fresnel*=.035;}
            vec3 lit=(base*dif*(1.-metal*.74)+(spec+ambient)*fresnel)*occlusion;
            lit+=sheen*rim*vec3(.18);
            lit=mix(lit,environment(p+n*.02,refract(-v,n,1./ior),ambient),transmit);
            lit+=base*c.a*1.65;
            lit=max(vec3(0),mix(vec3(dot(lit,vec3(.2126,.7152,.0722))),lit,1.19));
            lit=lit*(1.+lit*.16)/(1.+lit);
            frag=vec4(pow(max(lit,vec3(0)),vec3(.51)),1);
        }
        """;
    internal const string ParticleVertex="""
        #version 330 core
        layout(location=0) in vec3 center;
        layout(location=1) in vec2 corner;
        layout(location=2) in vec4 tint;
        uniform vec3 eye,forwardDir,rightDir;
        uniform vec2 lens,clip;
        uniform float size;
        out vec2 uv;
        out vec4 color;
        void main(){
            vec3 up=cross(rightDir,forwardDir);
            vec3 world=center+rightDir*corner.x*size+up*corner.y*size;
            vec3 p=world-eye;
            float z=dot(p,forwardDir);
            gl_Position=vec4(lens*vec2(dot(p,rightDir),dot(p,cross(forwardDir,rightDir))),clip.x*z+clip.y,z);
            uv=corner;color=tint;
        }
        """;
    internal const string ParticleFragment="""
        #version 330 core
        in vec2 uv;
        in vec4 color;
        out vec4 frag;
        void main(){
            float glow=smoothstep(1.0,0.12,length(uv));
            frag=vec4(color.rgb,color.a*glow);
        }
        """;
}
