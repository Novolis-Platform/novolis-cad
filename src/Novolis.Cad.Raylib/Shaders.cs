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
        uniform vec3 eye,forwardDir,rightDir;
        uniform vec2 lens;
        out vec3 p,n,c;
        out vec2 coord;
        out vec4 finish;
        void main(){
            p=position-eye;
            float z=dot(p,forwardDir);
            gl_Position=vec4(lens*vec2(dot(p,rightDir),dot(p,cross(forwardDir,rightDir))),1.0004*z-.04,z);
            n=normal;c=base;coord=uv;finish=surface;
        }
        """;
    internal const string Material="""
        #version 330 core
        in vec3 p,n,c;
        in vec2 coord;
        in vec4 finish;
        uniform sampler2D paint;
        layout(location=0) out vec4 pos;
        layout(location=1) out vec4 norm;
        layout(location=2) out vec4 albedo;
        void main(){
            vec3 color=c;
            if(finish.w>.5){
                vec4 ink=texture(paint,coord);
                color=ink.rgb+(1.-ink.a)*c;
            }
            pos=vec4(p,finish.x);
            norm=vec4(dot(n,p)>0.?-n:n,finish.y);
            albedo=vec4(color,finish.z);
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
        uniform sampler2D layer0,layer1,layer2;
        uniform vec3 lamp[48],tint[48],axis[48],side[48];
        uniform float layerId[48];
        uniform sampler2DArrayShadow depths;
        uniform int count,enhanced;
        uniform vec3 forwardDir,rightDir;
        uniform vec2 lens;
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
            return sky;
        }
        out vec4 frag;
        void main(){
            ivec2 pixel=ivec2(gl_FragCoord.xy);
            vec4 a=texelFetch(layer0,pixel,0),b=texelFetch(layer1,pixel,0),c=texelFetch(layer2,pixel,0);
            vec3 p=a.xyz,n=b.xyz,v=normalize(-p);
            if(dot(n,n)<.2){frag=vec4(.016,.023,.038,1);return;}
            float metal=a.w,rough=clamp(b.w,.07,1.);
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
            float occlusion=clamp(1.-ao*.096,.22,1.);
            vec3 dif=vec3(.095,.11,.13)*(.89+.11*n.y);
            vec3 spec=vec3(0.);
            float power=2./(rough*rough)-1.;
            for(int i=0;i<count;i++){
                vec3 d=lamp[i]-p;
                float dd=dot(d,d);
                vec3 l=normalize(d);
                float z=dot(-d,axis[i]);
                if(z<.02 || dd>190.)continue;
                vec2 uv=.5-.225*vec2(dot(d,side[i]),dot(d,cross(axis[i],side[i])))/z;
                float edge=max(abs(uv.x-.5),abs(uv.y-.5));
                if(edge>=.5)continue;
                float ref=1.0002-.02/max(z-max(.009,z*.012),.01);
                float vis=texture(depths,vec4(uv,layerId[i],ref));
                vec3 light=tint[i]*max(0.,dot(-l,axis[i]))*.084/(.55+dd)*(.025+.975*vis)*(1.-smoothstep(.4,.5,edge));
                float nl=max(dot(l,n),0.);
                dif+=nl*light;
                float h=max(dot(normalize(v+l),n),0.);
                spec+=light*nl*pow(h,power)*(power+2.)*.09;
            }
            vec3 reflection=reflect(-v,n);
            vec3 ambient=mix(vec3(.10,.13,.16),vec3(1.6,1.7,1.8),smoothstep(.08,.48,reflection.y));
            if(metal>.5 || rough<.3)ambient=environment(p+n*.025,reflection,ambient);
            vec3 fresnel=mix(vec3(.04),base,metal);
            vec3 lit=(base*dif*(1.-metal*.74)+(spec+ambient)*fresnel)*occlusion;
            lit+=base*c.a*1.65;
            lit=max(vec3(0),mix(vec3(dot(lit,vec3(.2126,.7152,.0722))),lit,1.13));
            lit=lit*(1.+lit*.16)/(1.+lit);
            frag=vec4(pow(max(lit,vec3(0)),vec3(.51)),1);
        }
        """;
}
