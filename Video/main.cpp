// Optional Windows worker. All capture, conversion and WebRTC processing lives here.
#include <windows.h>
#include <Processing.NDI.Lib.h>
#include <gst/app/gstappsrc.h>
#include <gst/webrtc/webrtc.h>
#include <gst/sdp/gstsdpmessage.h>
#include <nlohmann/json.hpp>
#include <thread>
#include <chrono>
#include <string>
#include <vector>
#include <algorithm>
#include <regex>
#include <stdexcept>
#include <memory>
using namespace std::chrono_literals;
using json=nlohmann::json;
using Clock=std::chrono::steady_clock;
static auto finder=NDIlib_find_instance_t{};
static std::vector<std::string> sources(){
    uint32_t n=0;
    auto src=NDIlib_find_get_current_sources(finder,&n);
    std::vector<std::string> names;
    for(uint32_t i=0;i<n;i++) names.emplace_back(src[i].p_ndi_name);
    return names;
}
struct Session {
    GstElement *pipe=nullptr,*peer=nullptr,*src=nullptr,*scale=nullptr,*enc=nullptr;
    NDIlib_recv_instance_t rx=nullptr;
    std::jthread capture;
    ~Session(){
        if(capture.joinable()){capture.request_stop();capture.join();}
        if(pipe)gst_element_set_state(pipe,GST_STATE_NULL);
        for(auto* e:{peer,src,scale,enc,pipe})if(e)gst_object_unref(e);
        if(rx)NDIlib_recv_destroy(rx);
    }
    void quality(int level){
        int widths[]={1280,854,640},heights[]={720,480,360},rates[]={1500,850,450};
        auto caps=gst_caps_new_simple("video/x-raw","format",G_TYPE_STRING,"NV12",
            "width",G_TYPE_INT,widths[level],"height",G_TYPE_INT,heights[level],nullptr);
        g_object_set(scale,"caps",caps,nullptr);gst_caps_unref(caps);
        g_object_set(enc,"bitrate",rates[level],nullptr);
    }
    void run(std::stop_token stop){
        int width=0,height=0,level=0,slow=0;
        auto next=Clock::now(),deadline=next+15s;
        int intervals[]={67,100,200};
        while(!stop.stop_requested()){
            GstWebRTCPeerConnectionState state;
            g_object_get(peer,"connection-state",&state,nullptr);
            if(state==GST_WEBRTC_PEER_CONNECTION_STATE_CONNECTED)deadline=Clock::now()+4s;
            if(Clock::now()>deadline||state==GST_WEBRTC_PEER_CONNECTION_STATE_FAILED||state==GST_WEBRTC_PEER_CONNECTION_STATE_CLOSED)break;
            NDIlib_video_frame_v2_t frame{};
            if(NDIlib_recv_capture_v2(rx,&frame,nullptr,nullptr,100)!=NDIlib_frame_type_video)continue;
            if(Clock::now()>=next && frame.xres>0 && frame.yres>0 && frame.FourCC==NDIlib_FourCC_video_type_UYVY){
                if(width!=frame.xres||height!=frame.yres){
                    width=frame.xres;height=frame.yres;
                    auto caps=gst_caps_new_simple("video/x-raw","format",G_TYPE_STRING,"UYVY",
                        "width",G_TYPE_INT,width,"height",G_TYPE_INT,height,"framerate",GST_TYPE_FRACTION,15,1,nullptr);
                    gst_app_src_set_caps(GST_APP_SRC(src),caps);gst_caps_unref(caps);
                }
                auto begin=Clock::now();
                auto buf=gst_buffer_new_allocate(nullptr,width*height*2,nullptr);
                for(int y=0;y<height;y++)gst_buffer_fill(buf,y*width*2,frame.p_data+y*frame.line_stride_in_bytes,width*2);
                bool behind=gst_app_src_get_current_level_buffers(GST_APP_SRC(src))>0;
                auto result=gst_app_src_push_buffer(GST_APP_SRC(src),buf);
                if(result!=GST_FLOW_OK||behind||Clock::now()-begin>40ms)slow++;
                else if(slow>0)slow--;
                if(slow>8){
                    if(level==2){NDIlib_recv_free_video_v2(rx,&frame);break;}
                    quality(++level);slow=0;
                }
                next=begin+std::chrono::milliseconds(intervals[level]);
            }
            NDIlib_recv_free_video_v2(rx,&frame);
        }
        gst_element_set_state(pipe,GST_STATE_NULL);
        NDIlib_recv_destroy(rx);rx=nullptr;
    }
    void set(const char* method,GstWebRTCSessionDescription* description){
        auto p=gst_promise_new();
        g_signal_emit_by_name(peer,method,description,p);
        auto result=gst_promise_wait(p);
        auto reply=gst_promise_get_reply(p);
        bool failed=result!=GST_PROMISE_RESULT_REPLIED||(reply&&gst_structure_has_field(reply,"error"));
        gst_promise_unref(p);gst_webrtc_session_description_free(description);
        if(failed)throw std::runtime_error(method);
    }
    std::string start(std::string name,std::string offer){
        auto all=sources();
        if(std::find(all.begin(),all.end(),name)==all.end())throw std::runtime_error("Unknown source");
        std::smatch match;
        if(!std::regex_search(offer,match,std::regex("a=rtpmap:([0-9]{1,3}) H264/90000")))throw std::runtime_error("H264 required");
        auto pt=match[1].str();
        std::string pipeline="webrtcbin name=peer bundle-policy=max-bundle appsrc name=frames is-live=true do-timestamp=true format=time max-buffers=1 leaky-type=downstream ! videoconvertscale ! capsfilter name=size ! mfh264enc name=encoder low-latency=true bitrate=1500 ! video/x-h264,profile=constrained-baseline ! h264parse ! rtph264pay config-interval=-1 aggregate-mode=zero-latency pt="+pt+" ! application/x-rtp,media=video,encoding-name=H264,clock-rate=90000,payload="+pt+" ! peer.";
        GError* error=nullptr;pipe=gst_parse_launch(pipeline.c_str(),&error);
        if(error||!pipe){if(error)g_error_free(error);throw std::runtime_error("Missing video plugins");}
        peer=gst_bin_get_by_name(GST_BIN(pipe),"peer");
        src=gst_bin_get_by_name(GST_BIN(pipe),"frames");
        scale=gst_bin_get_by_name(GST_BIN(pipe),"size");
        enc=gst_bin_get_by_name(GST_BIN(pipe),"encoder");
        quality(0);
        NDIlib_recv_create_v3_t cfg{};
        cfg.source_to_connect_to.p_ndi_name=name.c_str();
        cfg.color_format=NDIlib_recv_color_format_UYVY_BGRA;
        cfg.bandwidth=NDIlib_recv_bandwidth_lowest;
        cfg.allow_video_fields=false;
        rx=NDIlib_recv_create_v3(&cfg);
        if(!rx||gst_element_set_state(pipe,GST_STATE_PLAYING)==GST_STATE_CHANGE_FAILURE)throw std::runtime_error("Video unavailable");
        capture=std::jthread([this](std::stop_token stop){run(stop);});
        GstSDPMessage* parsed=nullptr;
        if(gst_sdp_message_new_from_text(offer.c_str(),&parsed)!=GST_SDP_OK)throw std::runtime_error("Bad offer");
        set("set-remote-description",gst_webrtc_session_description_new(GST_WEBRTC_SDP_TYPE_OFFER,parsed));
        auto p=gst_promise_new();g_signal_emit_by_name(peer,"create-answer",nullptr,p);gst_promise_wait(p);
        GstWebRTCSessionDescription* answer=nullptr;
        auto reply=gst_promise_get_reply(p);
        if(reply)gst_structure_get(reply,"answer",GST_TYPE_WEBRTC_SESSION_DESCRIPTION,&answer,nullptr);
        gst_promise_unref(p);
        if(!answer)throw std::runtime_error("No answer");
        set("set-local-description",answer);
        for(int i=0;i<80;i++){
            GstWebRTCICEGatheringState state;
            g_object_get(peer,"ice-gathering-state",&state,nullptr);
            if(state==GST_WEBRTC_ICE_GATHERING_STATE_COMPLETE)break;
            Sleep(40);
        }
        GstWebRTCSessionDescription* local=nullptr;
        g_object_get(peer,"local-description",&local,nullptr);
        if(!local)throw std::runtime_error("ICE unavailable");
        char* text=gst_sdp_message_as_text(local->sdp);
        std::string result(text);g_free(text);gst_webrtc_session_description_free(local);
        return result;
    }
};
int main(){
    SetPriorityClass(GetCurrentProcess(),BELOW_NORMAL_PRIORITY_CLASS);
    gst_init(nullptr,nullptr);
    if(!NDIlib_initialize())return 1;
    finder=NDIlib_find_create_v2();
    if(!finder)return 2;
    std::unique_ptr<Session> session;
    while(true){
        HANDLE h=CreateNamedPipeW(LR"(\\.\pipe\StageBraid.Video)",PIPE_ACCESS_DUPLEX|FILE_FLAG_FIRST_PIPE_INSTANCE,
            PIPE_TYPE_BYTE|PIPE_WAIT|PIPE_REJECT_REMOTE_CLIENTS,1,65536,65536,1000,nullptr);
        if(h==INVALID_HANDLE_VALUE)return 3;
        if(ConnectNamedPipe(h,nullptr)||GetLastError()==ERROR_PIPE_CONNECTED){
            std::string request;char chunk[2048];DWORD n=0;
            while(request.size()<131072&&ReadFile(h,chunk,sizeof chunk,&n,nullptr)&&n){
                request.append(chunk,n);if(request.find('\n')!=std::string::npos)break;
            }
            json response;
            try{
                auto q=json::parse(request);
                if(q.at("op")=="sources")response=sources();
                else{
                    session.reset();session=std::make_unique<Session>();
                    response["sdp"]=session->start(q.at("source"),q.at("sdp"));
                }
            }catch(...){session.reset();response["error"]="Preview unavailable";}
            auto bytes=response.dump()+"\n";
            WriteFile(h,bytes.data(),static_cast<DWORD>(bytes.size()),&n,nullptr);
            FlushFileBuffers(h);DisconnectNamedPipe(h);
        }
        CloseHandle(h);
    }
}
